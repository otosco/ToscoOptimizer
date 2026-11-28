using System.Text.Json;

namespace Tosco.Core.Models;

public sealed class CatalogValidationException : Exception
{
    public IReadOnlyList<string> Erros { get; }
    public CatalogValidationException(IReadOnlyList<string> erros)
        : base("Catálogo de tweaks inválido:\n- " + string.Join("\n- ", erros)) => Erros = erros;
}

/// <summary>Parser e validador do catálogo declarativo (tweaks.json / custom_tweaks.json).</summary>
public static class TweakCatalog
{
    public static readonly string[] TiposAcao = { "registry", "service", "bcdedit", "powercfg", "nic_property", "tcp_interface", "device_property", "schtask", "nvapi_drs" };
    public static readonly string[] TiposValor = { "dword", "qword", "string", "expand_string", "multi_string", "binary" };

    public const string JustificativaPersonalizado = "Ajuste personalizado: o Tosco não mediu o ganho; o rótulo marginal é o mais conservador possível.";

    private static readonly System.Text.RegularExpressions.Regex Percentual =
        new(@"(\d+(?:[.,]\d+)?)\s*%", System.Text.RegularExpressions.RegexOptions.Compiled);

    /// <summary>Maior percentual citado em um texto de métrica (ex.: "0% a +3%" retorna 3); null se não houver número.</summary>
    public static double? MaiorPercentual(string? texto)
    {
        double? max = null;
        foreach (System.Text.RegularExpressions.Match m in Percentual.Matches(texto ?? ""))
        {
            var v = double.Parse(m.Groups[1].Value.Replace(',', '.'), System.Globalization.CultureInfo.InvariantCulture);
            if (max is null || v > max) max = v;
        }
        return max;
    }

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        WriteIndented = true
    };

    public static List<TweakDefinition> Parse(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) throw new CatalogValidationException(new[] { "JSON vazio." });
        try
        {
            using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            if (doc.RootElement.ValueKind == JsonValueKind.Array)
                return JsonSerializer.Deserialize<List<TweakDefinition>>(json, Options) ?? new();
            return JsonSerializer.Deserialize<TweakCatalogFile>(json, Options)?.Tweaks ?? new();
        }
        catch (JsonException ex)
        {
            throw new CatalogValidationException(new[] { "JSON malformado: " + ex.Message });
        }
    }

    /// <summary>Parse + validação. Lança <see cref="CatalogValidationException"/> se houver qualquer erro.</summary>
    public static List<TweakDefinition> ParseAndValidate(string json)
    {
        var list = Parse(json);
        var erros = Validate(list);
        if (erros.Count > 0) throw new CatalogValidationException(erros);
        return list;
    }

    public static List<TweakDefinition> LoadMerged(string builtinJson, string? customPath)
    {
        var all = ParseAndValidate(builtinJson);
        if (!string.IsNullOrEmpty(customPath) && File.Exists(customPath))
        {
            // Arquivos personalizados anteriores à classificação continuam carregando: recebem o rótulo conservador "marginal".
            var custom = Parse(File.ReadAllText(customPath));
            foreach (var c in custom)
            {
                if (string.IsNullOrWhiteSpace(c.Classificacao)) c.Classificacao = ClassificacaoGanho.Marginal;
                if (string.IsNullOrWhiteSpace(c.JustificativaClassificacao)) c.JustificativaClassificacao = JustificativaPersonalizado;
            }
            var errosCustom = Validate(custom);
            if (errosCustom.Count > 0) throw new CatalogValidationException(errosCustom);
            var ids = new HashSet<string>(all.Select(t => t.Id), StringComparer.OrdinalIgnoreCase);
            var dup = custom.Where(c => ids.Contains(c.Id)).Select(c => c.Id).ToList();
            if (dup.Count > 0)
                throw new CatalogValidationException(new[] { "custom_tweaks.json: ids já existentes no catálogo: " + string.Join(", ", dup) });
            foreach (var c in custom) c.Personalizado = true;
            all.AddRange(custom);
        }
        return all;
    }

    public static List<string> Validate(IReadOnlyList<TweakDefinition> tweaks)
    {
        var erros = new List<string>();
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < tweaks.Count; i++)
        {
            var t = tweaks[i];
            var p = string.IsNullOrWhiteSpace(t.Id) ? $"tweaks[{i}]" : t.Id;
            void Req(string campo, string? v) { if (string.IsNullOrWhiteSpace(v)) erros.Add($"{p}: campo obrigatório ausente/vazio '{campo}'"); }

            Req("id", t.Id); Req("categoria", t.Categoria); Req("titulo", t.Titulo); Req("risco", t.Risco);
            Req("impacto_badge", t.ImpactoBadge);
            Req("o_que_faz", t.OQueFaz); Req("o_que_nao_faz", t.OQueNaoFaz);
            Req("ganho_real", t.GanhoReal); Req("quando_usar", t.QuandoUsar);
            Req("metricas.fps_medio", t.Metricas?.FpsMedio); Req("metricas.fps_1_low", t.Metricas?.Fps1Low);
            Req("metricas.input_lag", t.Metricas?.InputLag); Req("metricas.rede_ping", t.Metricas?.RedePing);

            ValidateClassificacao(t, p, erros);

            if (!string.IsNullOrWhiteSpace(t.Id) && !ids.Add(t.Id)) erros.Add($"{p}: id duplicado");
            if (!string.IsNullOrWhiteSpace(t.Risco) && !Risco.Validos.Contains(t.Risco)) erros.Add($"{p}: risco inválido '{t.Risco}'");
            if (t.AnticheatSafe is null) erros.Add($"{p}: campo obrigatório 'anticheat_safe' (true|false)");
            if (t.Hardware == null || t.Hardware.Count == 0) erros.Add($"{p}: 'hardware' deve ter ao menos um item (ex.: \"all\")");
            if (t.Aplicar == null || t.Aplicar.Count == 0) erros.Add($"{p}: 'aplicar' vazio");
            if (t.Reverter == null || t.Reverter.Count == 0) erros.Add($"{p}: 'reverter' vazio");

            foreach (var (lista, nome) in new[] { (t.Verificar, "verificar"), (t.Aplicar, "aplicar"), (t.Reverter, "reverter") })
                for (int j = 0; j < (lista?.Count ?? 0); j++)
                    ValidateAction(lista![j], $"{p}.{nome}[{j}]", nome != "aplicar", erros);

            // Proteção anti-cheat: ação que toca HVCI/VBS/TPM/DEP/CFG/testsigning NUNCA pode ser "safe".
            if (t.AnticheatSafe == true && AntiCheatGuard.TouchesSensitive(t))
                erros.Add($"{p}: marcado anticheat_safe=true mas altera componente sensível (HVCI/VBS/TPM/DEP/CFG/testsigning)");
        }
        return erros;
    }

    /// <summary>Classificação obrigatória e coerente: placebo/marginal nunca prometem ganho grande.</summary>
    private static void ValidateClassificacao(TweakDefinition t, string p, List<string> erros)
    {
        if (string.IsNullOrWhiteSpace(t.Classificacao))
        {
            erros.Add($"{p}: campo obrigatório ausente/vazio 'classificacao'");
            return;
        }
        if (!ClassificacaoGanho.Validas.Contains(t.Classificacao))
        {
            erros.Add($"{p}: classificacao inválida '{t.Classificacao}' (use ganho_comprovado | marginal | placebo | risco_seguranca)");
            return;
        }
        if (string.IsNullOrWhiteSpace(t.JustificativaClassificacao) || t.JustificativaClassificacao.Trim().Length < 20)
            erros.Add($"{p}: 'justificativa_classificacao' obrigatória (mínimo 20 caracteres)");
        if (t.Classificacao == ClassificacaoGanho.GanhoComprovado && (t.JustificativaClassificacao?.Trim().Length ?? 0) < 60)
            erros.Add($"{p}: ganho_comprovado exige justificativa detalhada (fonte ou medição, mínimo 60 caracteres)");

        if (ClassificacaoGanho.TetoFpsPercentual(t.Classificacao) is double teto
            && MaiorPercentual(t.Metricas?.FpsMedio) is double declarado && declarado > teto)
            erros.Add($"{p}: classificacao '{t.Classificacao}' incoerente com metricas.fps_medio ('{t.Metricas!.FpsMedio}'): teto de {teto}%");

        var badge = (t.ImpactoBadge ?? "").TrimStart().ToLowerInvariant();
        if (t.Classificacao == ClassificacaoGanho.Placebo && (badge.StartsWith("alto") || badge.StartsWith("médio") || badge.StartsWith("medio")))
            erros.Add($"{p}: classificacao 'placebo' incoerente com impacto_badge '{t.ImpactoBadge}'");
        if (t.Classificacao == ClassificacaoGanho.Marginal && badge.StartsWith("alto"))
            erros.Add($"{p}: classificacao 'marginal' incoerente com impacto_badge '{t.ImpactoBadge}'");

        if (t.Classificacao == ClassificacaoGanho.RiscoSeguranca && t.Risco != Risco.Avancado)
            erros.Add($"{p}: classificacao 'risco_seguranca' exige risco 'avancado'");
    }

    private static void ValidateAction(TweakAction a, string p, bool permiteAusente, List<string> erros)
    {
        if (!TiposAcao.Contains(a.Tipo)) { erros.Add($"{p}: tipo inválido '{a.Tipo}'"); return; }
        void Req(string campo, string? v) { if (string.IsNullOrWhiteSpace(v)) erros.Add($"{p}: '{campo}' obrigatório para tipo {a.Tipo}"); }
        switch (a.Tipo)
        {
            case "registry":
                Req("hive", a.Hive); Req("caminho", a.Caminho); Req("nome", a.Nome);
                if (a.Hive != null && a.Hive != "HKLM" && a.Hive != "HKCU") erros.Add($"{p}: hive deve ser HKLM ou HKCU");
                if (!a.Ausente)
                {
                    Req("valor_tipo", a.ValorTipo);
                    if (a.Valor is null) erros.Add($"{p}: 'valor' obrigat\u00f3rio para tipo {a.Tipo}");
                    if (a.ValorTipo != null && !TiposValor.Contains(a.ValorTipo)) erros.Add($"{p}: valor_tipo inválido '{a.ValorTipo}'");
                    if (a.ValorTipo is "dword" or "qword" && a.Valor != null && !long.TryParse(a.Valor, out _) && !ulong.TryParse(a.Valor, out _))
                        erros.Add($"{p}: valor não numérico para {a.ValorTipo}");
                }
                break;
            case "service":
                Req("nome", a.Nome);
                if (!a.Ausente && a.Inicio is not ("auto" or "manual" or "disabled")) erros.Add($"{p}: 'inicio' deve ser auto|manual|disabled");
                break;
            case "bcdedit":
                Req("configuracao", a.Configuracao);
                if (!a.Ausente) Req("valor", a.Valor);
                break;
            case "powercfg":
                Req("subgrupo", a.Subgrupo); Req("configuracao", a.Configuracao); Req("valor", a.Valor);
                if (a.Valor != null && !long.TryParse(a.Valor, out _)) erros.Add($"{p}: powercfg 'valor' deve ser inteiro");
                break;
            case "nic_property":
                Req("palavra_chave", a.PalavraChave); Req("valor", a.Valor);
                if (a.ValorTipo != null && !TiposValor.Contains(a.ValorTipo)) erros.Add($"{p}: valor_tipo invalido '{a.ValorTipo}'");
                break;
            case "tcp_interface":
                Req("nome", a.Nome);
                if (!a.Ausente) Req("valor", a.Valor);
                if (a.ValorTipo != null && !TiposValor.Contains(a.ValorTipo)) erros.Add($"{p}: valor_tipo invalido '{a.ValorTipo}'");
                break;
            case "device_property":
                Req("palavra_chave", a.PalavraChave); Req("caminho", a.Caminho); Req("nome", a.Nome);
                if (a.PalavraChave != null && !a.PalavraChave.Contains(':')) erros.Add($"{p}: palavra_chave deve ser 'BARRAMENTO:Classe' (ex.: PCI:Display)");
                if (!a.Ausente) Req("valor", a.Valor);
                break;
            case "nvapi_drs":
                // nome = id do setting DRS em hex ("0x1057EB71"); valor = DWORD decimal. Só settings conhecidos e valores que o Tosco aplica.
                Req("nome", a.Nome);
                if (a.Nome != null)
                {
                    var def = Nvidia.NvDrsSettings.TentaParseId(a.Nome, out var nvId) ? Nvidia.NvDrsSettings.Buscar(nvId) : null;
                    if (def is null) { erros.Add($"{p}: setting NVIDIA DRS desconhecido '{a.Nome}'"); break; }
                    if (!a.Ausente)
                    {
                        Req("valor", a.Valor);
                        if (a.Valor != null && !(uint.TryParse(a.Valor, out var nvVal) && def.ValoresAplicaveis.Contains(nvVal)))
                            erros.Add($"{p}: valor '{a.Valor}' não permitido para {def.Nome}");
                    }
                }
                break;
            case "schtask":
                Req("nome", a.Nome);
                if (!a.Ausente && a.Valor is not ("enabled" or "disabled")) erros.Add($"{p}: schtask 'valor' deve ser enabled|disabled");
                break;
        }
        if (a.Ausente && !permiteAusente) erros.Add($"{p}: 'ausente' não é permitido em aplicar");
    }

    public static string Serialize(IEnumerable<TweakDefinition> tweaks)
        => JsonSerializer.Serialize(new TweakCatalogFile { Tweaks = tweaks.ToList() }, Options);
}
