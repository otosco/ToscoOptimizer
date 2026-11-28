using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Tosco.Core.Engine;
using Tosco.Core.Models;

namespace Tosco.Core.Diff;

/// <summary>Classe de uma mudança extraída: valido | placebo | ruido | informativo.</summary>
public static class ClasseChave
{
    public const string Valido = "valido";
    public const string Placebo = "placebo";
    public const string Ruido = "ruido";
    /// <summary>Remoções: reportadas, porém nunca exportadas como toggle.</summary>
    public const string Informativo = "informativo";
}

/// <summary>Uma mudança detectada entre dois snapshots, já classificada.</summary>
public sealed record ChaveExtraida(
    string Origem,        // registry | bcdedit
    DiffKind Tipo,
    string Hive,          // HKLM | HKCU | BCD
    string Caminho,       // caminho do Registro (vazio para bcdedit)
    string Nome,
    string ValorTipo,
    string? Antes,
    string? Depois,
    string Classe,
    string Motivo)
{
    public string Local => Origem == "bcdedit" ? "bcdedit" : $"{Hive}\\{Caminho}";
    /// <summary>Chave estável usada para selecionar/deduplicar na exportação.</summary>
    public string Chave => $"{Origem}|{Hive}|{Caminho}|{Nome}".ToLowerInvariant();
}

public sealed record AnaliseSnapshot(
    IReadOnlyList<ChaveExtraida> Validas,
    IReadOnlyList<ChaveExtraida> Placebos,
    IReadOnlyList<ChaveExtraida> Informativas,
    int RuidoDescartado,
    int TotalBruto);

public sealed record ExportResult(string Caminho, int Adicionados, int JaExistentes, IReadOnlyList<string> Ids);

/// <summary>Estado capturado: Registro + configurações de boot (bcdedit). Serviços fazem parte do Registro (Services\*\Start).</summary>
public sealed class SistemaSnapshot
{
    public DateTime CapturadoEm { get; init; } = DateTime.UtcNow;
    public RegistrySnapshot Registro { get; init; } = new();
    public Dictionary<string, string> Bcd { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Chaves do Registro puladas por falta de permissão durante a captura.</summary>
    public int ChavesIgnoradas => Registro.IgnoradasPorPermissao;
}

/// <summary>
/// Extrator de Tweaks / Detector de Placebos. Fluxo: captura estado inicial → usuário roda uma ferramenta externa →
/// captura estado atual → diff → remove ruído do Windows → classifica (válido x placebo) → exporta toggles para custom_tweaks.json.
/// </summary>
public sealed class SnapshotDiffService
{
    /// <summary>Árvores observadas (spec Fase 3). Serviços ficam em HKLM\SYSTEM\CurrentControlSet\Services.</summary>
    public static readonly IReadOnlyList<SnapshotRoot> RaizesPadrao = new[]
    {
        new SnapshotRoot("HKLM", @"SYSTEM\CurrentControlSet"),
        new SnapshotRoot("HKLM", @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia"),
        new SnapshotRoot("HKLM", @"SOFTWARE\Policies"),
        new SnapshotRoot("HKCU", @"Control Panel"),
        new SnapshotRoot("HKCU", @"SOFTWARE\Microsoft\Windows\CurrentVersion"),
    };

    /// <summary>
    /// Chaves conhecidas sem efeito real no Windows 10/11 (nome do valor, case-insensitive) -> motivo.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string> PlacebosConhecidos =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["useplatformclock"] = Loc.K("Possível Placebo / Obsoleto: 'useplatformclock' força o HPET como fonte de tempo e, em medições conhecidas, AUMENTA a latência no Windows 10/11. Não é um ganho; o padrão (ausente) é o recomendado."),
            ["AlwaysUnloadDLL"] = Loc.K("Possível Placebo / Obsoleto: 'AlwaysUnloadDLL' é ignorada pelo Windows desde a era do Windows 2000/XP; não libera RAM nem acelera nada no Windows 10/11."),
            ["IRQ8Priority"] = Loc.K("Possível Placebo / Obsoleto: 'IRQ8Priority' (prioridade do relógio de tempo real) não é lida pelo agendador de interrupções do Windows moderno."),
            ["IoPageLockLimit"] = Loc.K("Possível Placebo / Obsoleto: 'IoPageLockLimit' é ignorada pelo gerenciador de memória do Windows 10/11 (o limite é dinâmico)."),
        };

    // Caminhos que mudam sozinhos (MRUs, caches, telemetria de uso, enumeração de dispositivos).
    private static readonly string[] CaminhosRuido =
    {
        @"\mru", "recentdocs", "userassist", @"\bagmru", @"\bags\", "shellnoroam", @"\enum\", @"\cache", "cachedata",
        @"explorer\streams", "typedpaths", "runmru", "comdlg32", "opensavepidlmru", @"\pushnotifications", @"\wpn",
        @"\appmodel\", @"\capabilityaccessmanager", @"\perflib", @"\hardware profiles\", @"\control\deviceclasses",
        @"\control\wmi\autologger", @"\control\session manager\appcompatcache", @"\control\watchdog",
        @"\control\usbflags", @"\control\timezoneinformation", @"\control\cryptography",
        @"\explorer\featureusage", @"\explorer\recent", @"\explorer\startpage", @"\explorer\taskband",
        @"\uninstall\", @"\installer\", @"\appx\", @"\themes\history", @"\authentication\logonui",
        @"\devicepairing", @"\explorer\sessioninfo", @"\explorer\modules", @"\eventlog\", @"\services\bam\", @"\services\dam\",
        @"\control\terminal server", @"\control\crashcontrol",
    };

    private static readonly Regex NomeRuido = new(
        @"^(.*(timestamp|filetime|lastwrite|lastused|lastaccess|lastrun|lastseen|lastupdate|lastmodified|lastchecked|lastsuccess|lastlogon|lastboot|lastshutdown|installtime|installdate|uptime|lasttime|lastdate)\w*|mrulist\w*|mruorder|order|sequencenumber|generation|runcount|usagecount)$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private readonly RegistryAccessor _reg;
    private readonly ICommandRunner _runner;
    private readonly IReadOnlyList<SnapshotRoot> _roots;
    private readonly int _profundidade;

    public SnapshotDiffService(RegistryAccessor reg, ICommandRunner runner, IEnumerable<SnapshotRoot>? raizes = null, int profundidade = 5)
    {
        _reg = reg;
        _runner = runner;
        _roots = (raizes ?? RaizesPadrao).ToList();
        _profundidade = profundidade;
    }

    // ---------- Captura ----------
    public SistemaSnapshot Capturar()
    {
        var reg = RegistrySnapshot.Capture(_reg, _roots, _profundidade, p => EhCaminhoRuido(p));
        return new SistemaSnapshot { Registro = reg, Bcd = CapturarBcd() };
    }

    private Dictionary<string, string> CapturarBcd()
    {
        var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            var r = _runner.Run("bcdedit", "/enum {current}");
            if (!r.Ok) return dict;
            foreach (var line in r.StdOut.Split('\n'))
            {
                var m = Regex.Match(line.TrimEnd('\r'), @"^(\S+)\s{2,}(.+?)\s*$");
                if (!m.Success) continue;
                var nome = m.Groups[1].Value;
                if (nome.StartsWith("---") || nome.Equals("identifier", StringComparison.OrdinalIgnoreCase)) continue;
                dict[nome] = m.Groups[2].Value;
            }
        }
        catch { /* bcdedit indisponível: seguimos só com o Registro */ }
        return dict;
    }

    // ---------- Análise ----------
    public static AnaliseSnapshot Analisar(SistemaSnapshot antes, SistemaSnapshot depois)
    {
        var validas = new List<ChaveExtraida>();
        var placebos = new List<ChaveExtraida>();
        var info = new List<ChaveExtraida>();
        int ruido = 0, bruto = 0;

        void Classificar(ChaveExtraida c)
        {
            bruto++;
            if (PlacebosConhecidos.TryGetValue(c.Nome, out var motivo))
                placebos.Add(c with { Classe = ClasseChave.Placebo, Motivo = Loc.T(motivo) });
            else if (EhRuido(c, out var porque)) ruido++;
            else if (c.Tipo == DiffKind.Removido)
                info.Add(c with { Classe = ClasseChave.Informativo, Motivo = Loc.T("Valor removido pela ferramenta. Remoções não são exportadas como toggle (use o Reverter/Backup do Tosco).") });
            else validas.Add(c with { Classe = ClasseChave.Valido, Motivo = Loc.T("Alteração persistente, sem padrão de ruído do Windows. Eficácia não garantida: valide com medições.") });
        }

        foreach (var d in RegistrySnapshot.Diff(antes.Registro, depois.Registro))
        {
            var (hive, caminho) = SplitLocal(d.Local);
            var (tipoA, dadoA) = SplitValor(d.Antes);
            var (tipoD, dadoD) = SplitValor(d.Depois);
            Classificar(new ChaveExtraida("registry", d.Tipo, hive, caminho, d.Nome, tipoD ?? tipoA ?? "string", dadoA, dadoD, "", ""));
        }

        foreach (var (k, vOld) in antes.Bcd)
        {
            if (!depois.Bcd.TryGetValue(k, out var vNew)) Classificar(Bcd(DiffKind.Removido, k, vOld, null));
            else if (!string.Equals(vOld, vNew, StringComparison.OrdinalIgnoreCase)) Classificar(Bcd(DiffKind.Alterado, k, vOld, vNew));
        }
        foreach (var (k, vNew) in depois.Bcd)
            if (!antes.Bcd.ContainsKey(k)) Classificar(Bcd(DiffKind.Adicionado, k, null, vNew));

        return new AnaliseSnapshot(validas, placebos, info, ruido, bruto);

        static ChaveExtraida Bcd(DiffKind t, string nome, string? a, string? d) =>
            new("bcdedit", t, "BCD", "", nome, "string", a, d, "", "");
    }

    public AnaliseSnapshot Comparar(SistemaSnapshot inicial) => Analisar(inicial, Capturar());

    // ---------- Filtro de ruído ----------
    public static bool EhCaminhoRuido(string caminho)
    {
        var p = "\\" + caminho.ToLowerInvariant() + "\\";
        foreach (var n in CaminhosRuido)
            if (p.Contains(n, StringComparison.Ordinal)) return true;
        return false;
    }

    public static bool EhRuido(ChaveExtraida c, out string motivo)
    {
        motivo = "";
        if (c.Origem == "registry" && EhCaminhoRuido(c.Caminho)) { motivo = Loc.T("caminho de MRU/cache/telemetria do Windows"); return true; }
        if (c.Origem == "registry" && NomeRuido.IsMatch(c.Nome)) { motivo = Loc.T("valor de timestamp/contador interno"); return true; }
        if (c.ValorTipo is "qword" or "dword" && c.Tipo == DiffKind.Alterado
            && ulong.TryParse(c.Antes, NumberStyles.None, CultureInfo.InvariantCulture, out var a)
            && ulong.TryParse(c.Depois, NumberStyles.None, CultureInfo.InvariantCulture, out var d)
            && a > 100_000_000_000_000_000UL && d > 100_000_000_000_000_000UL)
        { motivo = Loc.T("FILETIME (data/hora) mudando sozinho"); return true; }
        if (c.ValorTipo == "binary" && ((c.Depois?.Length ?? 0) > 128 || (c.Antes?.Length ?? 0) > 128))
        { motivo = Loc.T("blob binário grande (cache/estado interno)"); return true; }
        return false;
    }

    private static (string hive, string caminho) SplitLocal(string local)
    {
        var i = local.IndexOf('\\');
        return i < 0 ? (local, "") : (local[..i], local[(i + 1)..]);
    }

    private static (string? tipo, string? dado) SplitValor(string? v)
    {
        if (v is null) return (null, null);
        var i = v.IndexOf(':');
        return i < 0 ? ("string", v) : (v[..i], v[(i + 1)..]);
    }

    // ---------- Exportação ----------
    public static string CaminhoCustomPadrao => ToscoService.CustomTweaksPath;

    public static string IdPara(ChaveExtraida c)
    {
        var baseNome = Regex.Replace((c.Nome.Length == 0 ? "default" : c.Nome).ToLowerInvariant(), "[^a-z0-9]+", "_").Trim('_');
        if (baseNome.Length > 40) baseNome = baseNome[..40];
        var hash = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(c.Chave)))[..6].ToLowerInvariant();
        return $"custom_{baseNome}_{hash}";
    }

    /// <summary>Converte uma chave válida em tweak reversível (aplicar = valor novo; reverter = valor anterior ou remoção).</summary>
    public static TweakDefinition ParaTweak(ChaveExtraida c)
    {
        bool hklm = c.Hive.Equals("HKLM", StringComparison.OrdinalIgnoreCase) || c.Origem == "bcdedit";
        var nomeReg = c.Nome.Length == 0 ? "(default)" : c.Nome;
        string alvo = c.Origem == "bcdedit" ? $"bcdedit /set {c.Nome} {c.Depois}" : $"{c.Hive}\\{c.Caminho} :: {nomeReg}";

        TweakAction Acao(string? valor, string? tipo, bool ausente)
        {
            if (c.Origem == "bcdedit")
                return new TweakAction { Tipo = "bcdedit", Configuracao = c.Nome, Valor = ausente ? null : valor, Ausente = ausente };
            return new TweakAction
            {
                Tipo = "registry", Hive = c.Hive.ToUpperInvariant(), Caminho = c.Caminho, Nome = nomeReg,
                ValorTipo = ausente ? null : tipo, Valor = ausente ? null : valor, Ausente = ausente
            };
        }

        var aplicar = Acao(c.Depois, c.ValorTipo, false);
        var reverter = c.Antes is null ? Acao(null, null, true) : Acao(c.Antes, c.ValorTipo, false);

        return new TweakDefinition
        {
            Id = IdPara(c),
            Categoria = "personalizado",
            Titulo = Loc.T("Extraído: {0}", nomeReg),
            Risco = Risco.Avancado,
            AnticheatSafe = false, // não verificado: fica oculto no Modo Seguro Anti-Cheat
            Hardware = new() { "all" },
            RequerReinicio = hklm,
            Classificacao = ClassificacaoGanho.Marginal,
            JustificativaClassificacao = Loc.T("Extraído por diferença de snapshot: o Tosco só observou a mudança e não mediu ganho. O rótulo marginal é o mais conservador possível."),
            ImpactoBadge = Loc.T("Personalizado / Não medido"),
            Metricas = new TweakMetricas
            {
                FpsMedio = Loc.T("Não medido"), Fps1Low = Loc.T("Não medido"), InputLag = Loc.T("Não medido"), RedePing = Loc.T("Não medido"), RamCpu = Loc.T("Não medido")
            },
            OQueFaz = Loc.T("Define {0} para '{1}' (tipo {2}). Valor anterior capturado: {3}. Extraído automaticamente por diferença de snapshot do Registro/BCD.", alvo, c.Depois, c.ValorTipo, c.Antes ?? Loc.T("ausente")),
            OQueNaoFaz = Loc.T("Não prova que o Windows 10/11 usa esta chave: o Tosco só observou que uma ferramenta a alterou. Não replica as demais alterações da ferramenta original."),
            GanhoReal = Loc.T("Não medido. Meça antes/depois no seu jogo (FPS médio, 1% Low, latência) e reverta se não houver diferença real."),
            QuandoUsar = Loc.T("Somente se você entende a chave e quer reproduzir uma ferramenta externa de forma reversível e auditável. Na dúvida, não ative."),
            Verificar = new() { Acao(c.Depois, c.ValorTipo, false) },
            Aplicar = new() { aplicar },
            Reverter = new() { reverter },
            Personalizado = true
        };
    }

    /// <summary>Exporta as chaves válidas (todas, ou só as informadas em <paramref name="chavesSelecionadas"/>) para custom_tweaks.json, mesclando com o que já existe.</summary>
    public static ExportResult Exportar(AnaliseSnapshot analise, string? caminho = null, IEnumerable<string>? chavesSelecionadas = null)
    {
        caminho ??= CaminhoCustomPadrao;
        var sel = chavesSelecionadas is null ? null : new HashSet<string>(chavesSelecionadas, StringComparer.OrdinalIgnoreCase);

        var novos = analise.Validas
            .Where(c => c.Tipo != DiffKind.Removido && (sel is null || sel.Contains(c.Chave)))
            .Select(ParaTweak)
            .GroupBy(t => t.Id, StringComparer.OrdinalIgnoreCase).Select(g => g.First())
            .ToList();

        var erros = TweakCatalog.Validate(novos);
        if (erros.Count > 0) throw new CatalogValidationException(erros);

        var existentes = File.Exists(caminho) ? TweakCatalog.ParseAndValidate(File.ReadAllText(caminho)) : new List<TweakDefinition>();
        var ids = new HashSet<string>(existentes.Select(t => t.Id), StringComparer.OrdinalIgnoreCase);
        var adicionar = novos.Where(t => !ids.Contains(t.Id)).ToList();
        existentes.AddRange(adicionar);

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(caminho))!);
        File.WriteAllText(caminho, TweakCatalog.Serialize(existentes), new UTF8Encoding(false));
        return new ExportResult(caminho, adicionar.Count, novos.Count - adicionar.Count, adicionar.Select(t => t.Id).ToList());
    }
}
