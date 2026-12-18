using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Tosco.Core.Engine;

namespace Tosco.Core.Apps;

/// <summary>Pacote Appx instalado para o usuário atual.</summary>
public sealed record AppInstalado(string Nome, string PacoteCompleto, string Familia, string? Local, bool NaoRemovivel, bool Framework, string Assinatura);

public sealed record AppOperacao(bool Ok, string Erro);

/// <summary>Fonte do Appx (PowerShell no Windows real; falsa nos testes, nunca remove nada de verdade).</summary>
public interface IAppxSource
{
    IReadOnlyList<AppInstalado> Listar();
    AppOperacao Remover(string pacoteCompleto);
    AppOperacao Reinstalar(string local);
}

/// <summary>Executa Get/Remove/Add-AppxPackage via powershell.exe -EncodedCommand (sem interpolar texto não validado).</summary>
public sealed class PowerShellAppxSource : IAppxSource
{
    private static readonly Regex NomeCompleto = new(@"^[A-Za-z0-9._~\-]{3,220}$", RegexOptions.Compiled);
    private readonly ICommandRunner _runner;

    public PowerShellAppxSource(ICommandRunner runner) => _runner = runner;

    public static string Codificar(string script) => Convert.ToBase64String(Encoding.Unicode.GetBytes(script));

    private CommandResult Ps(string script) =>
        _runner.Run("powershell.exe", "-NoProfile -NonInteractive -EncodedCommand " + Codificar(script));

    public IReadOnlyList<AppInstalado> Listar()
    {
        const string script =
            "$ErrorActionPreference='Stop'; [Console]::OutputEncoding=[Text.Encoding]::UTF8; " +
            "@(Get-AppxPackage | ForEach-Object { [pscustomobject]@{ n=$_.Name; f=$_.PackageFullName; fam=$_.PackageFamilyName; " +
            "l=$_.InstallLocation; nr=[bool]$_.NonRemovable; fw=[bool]$_.IsFramework; s=[string]$_.SignatureKind } }) | ConvertTo-Json -Compress";
        var r = Ps(script);
        if (!r.Ok) throw new InvalidOperationException(Loc.T("Não foi possível listar os aplicativos: {0}", Primeira(r.StdErr)));
        return ParseLista(r.StdOut);
    }

    public static IReadOnlyList<AppInstalado> ParseLista(string json)
    {
        var lista = new List<AppInstalado>();
        if (string.IsNullOrWhiteSpace(json)) return lista;
        using var doc = JsonDocument.Parse(json);
        var itens = doc.RootElement.ValueKind == JsonValueKind.Array ? doc.RootElement.EnumerateArray().ToList() : new List<JsonElement> { doc.RootElement };
        foreach (var e in itens)
        {
            if (e.ValueKind != JsonValueKind.Object) continue;
            string S(string p) => e.TryGetProperty(p, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
            bool B(string p) => e.TryGetProperty(p, out var v) && v.ValueKind == JsonValueKind.True;
            if (S("n").Length == 0 || S("f").Length == 0) continue;
            lista.Add(new AppInstalado(S("n"), S("f"), S("fam"), S("l") is { Length: > 0 } l ? l : null, B("nr"), B("fw"), S("s")));
        }
        return lista;
    }

    public AppOperacao Remover(string pacoteCompleto)
    {
        if (!NomeCompleto.IsMatch(pacoteCompleto)) return new(false, Loc.T("Nome de pacote inválido."));
        var r = Ps($"$ErrorActionPreference='Stop'; Remove-AppxPackage -Package '{pacoteCompleto}'");
        return r.Ok ? new(true, "") : new(false, Primeira(r.StdErr, r.StdOut));
    }

    public AppOperacao Reinstalar(string local)
    {
        // Só reinstala a partir do manifesto que o próprio Windows mantém em WindowsApps (nada de caminhos arbitrários).
        var raiz = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "WindowsApps") + Path.DirectorySeparatorChar;
        string manifesto;
        try { manifesto = Path.GetFullPath(Path.Combine(local, "AppxManifest.xml")); }
        catch { return new(false, Loc.T("Local de instalação inválido.")); }
        if (!manifesto.StartsWith(raiz, StringComparison.OrdinalIgnoreCase) || manifesto.Contains('\'') || !File.Exists(manifesto))
            return new(false, Loc.T("Os arquivos do aplicativo não estão mais no PC. Reinstale pela Microsoft Store."));
        var r = Ps($"$ErrorActionPreference='Stop'; Add-AppxPackage -Register '{manifesto}' -DisableDevelopmentMode");
        return r.Ok ? new(true, "") : new(false, Primeira(r.StdErr, r.StdOut));
    }

    private static string Primeira(params string[] textos)
    {
        foreach (var t in textos)
            if (!string.IsNullOrWhiteSpace(t)) return t.Trim().Split('\n')[0].Trim();
        return Loc.T("falha desconhecida");
    }
}

/// <summary>Entrada do registro do que o Tosco removeu (permite reinstalar/reverter quando possível).</summary>
public sealed class RegistroApp
{
    [JsonPropertyName("pacote")] public string Pacote { get; set; } = "";
    [JsonPropertyName("nome")] public string Nome { get; set; } = "";
    [JsonPropertyName("pacote_completo")] public string PacoteCompleto { get; set; } = "";
    [JsonPropertyName("familia")] public string Familia { get; set; } = "";
    [JsonPropertyName("local")] public string? Local { get; set; }
    [JsonPropertyName("removido_em")] public DateTime RemovidoEm { get; set; }
}

public sealed class AppItem
{
    [JsonPropertyName("pacote")] public string Pacote { get; set; } = "";
    [JsonPropertyName("nome")] public string Nome { get; set; } = "";
    [JsonPropertyName("descricao")] public string Descricao { get; set; } = "";
    [JsonPropertyName("grupo")] public string Grupo { get; set; } = "";
    [JsonPropertyName("removivel")] public bool Removivel { get; set; }
    [JsonPropertyName("versoes")] public int Versoes { get; set; }
}

public sealed class AppsResultado
{
    [JsonPropertyName("removidos")] public List<string> Removidos { get; } = new();
    [JsonPropertyName("ignorados")] public List<string> Ignorados { get; } = new();
    [JsonPropertyName("erros")] public List<string> Erros { get; } = new();
    [JsonPropertyName("ok")] public bool Ok => Erros.Count == 0;
}

public sealed class AppsListagem
{
    [JsonPropertyName("apps")] public List<AppItem> Apps { get; set; } = new();
    [JsonPropertyName("protegidos")] public List<AppItem> Protegidos { get; set; } = new();
    [JsonPropertyName("removidos")] public List<RegistroApp> Removidos { get; set; } = new();
    [JsonPropertyName("erro")] public string? Erro { get; set; }
}

/// <summary>
/// Remoção segura de apps pré-instalados para o usuário atual. Apps protegidos, frameworks, pacotes não removíveis
/// e qualquer pacote fora do catálogo nunca são removidos, mesmo que a UI peça.
/// </summary>
public sealed class AppsService
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    private readonly IAppxSource _fonte;
    private readonly AppsCatalogo _catalogo;
    private readonly string _registroPath;
    private readonly object _gate = new();

    public AppsService(IAppxSource fonte, AppsCatalogo catalogo, string? registroPath = null)
    {
        _fonte = fonte;
        _catalogo = catalogo;
        _registroPath = registroPath ?? CaminhoPadrao;
    }

    public static string CaminhoPadrao => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ToscoOptimizer", "apps_removidos.json");

    private bool Elegivel(AppInstalado a, AppDefinicao? d) =>
        d is not null && d.Grupo != AppGrupo.Protegido && !a.NaoRemovivel && !a.Framework
        && !a.Assinatura.Equals("System", StringComparison.OrdinalIgnoreCase);

    public AppsListagem Detectar()
    {
        var res = new AppsListagem { Removidos = Removidos() };
        IReadOnlyList<AppInstalado> instalados;
        try { instalados = _fonte.Listar(); }
        catch (Exception ex) { res.Erro = ex.Message; return res; }

        foreach (var grupo in instalados.GroupBy(a => a.Nome, StringComparer.OrdinalIgnoreCase))
        {
            var d = _catalogo.Buscar(grupo.Key);
            if (d is null) continue; // desconhecido: nem aparece (nunca arriscamos pacotes de sistema)
            var item = new AppItem
            {
                Pacote = grupo.Key, Nome = _catalogo.Nome(d, Loc.Lang), Descricao = _catalogo.Descricao(d, Loc.Lang), Grupo = d.Grupo,
                Removivel = grupo.All(a => Elegivel(a, d)), Versoes = grupo.Count()
            };
            (d.Grupo == AppGrupo.Protegido ? res.Protegidos : res.Apps).Add(item);
        }
        res.Apps = res.Apps.OrderBy(a => OrdemGrupo(a.Grupo)).ThenBy(a => a.Nome, StringComparer.CurrentCultureIgnoreCase).ToList();
        res.Protegidos = res.Protegidos.OrderBy(a => a.Nome, StringComparer.CurrentCultureIgnoreCase).ToList();
        return res;
    }

    private static int OrdemGrupo(string g) => g switch { AppGrupo.Seguro => 0, AppGrupo.Opcional => 1, AppGrupo.NaoRecomendado => 2, _ => 3 };

    /// <summary>Pré-visualização (dry-run): o que seria removido e o que seria ignorado, sem tocar em nada.</summary>
    public AppsResultado Previsualizar(IEnumerable<string> pacotes) => Executar(pacotes, simular: true);

    public AppsResultado Remover(IEnumerable<string> pacotes) => Executar(pacotes, simular: false);

    private AppsResultado Executar(IEnumerable<string> pacotes, bool simular)
    {
        var r = new AppsResultado();
        IReadOnlyList<AppInstalado> instalados;
        try { instalados = _fonte.Listar(); }
        catch (Exception ex) { r.Erros.Add(ex.Message); return r; }

        foreach (var nome in pacotes.Where(p => !string.IsNullOrWhiteSpace(p)).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var alvos = instalados.Where(a => a.Nome.Equals(nome, StringComparison.OrdinalIgnoreCase)).ToList();
            var d = _catalogo.Buscar(nome);
            if (alvos.Count == 0) { r.Ignorados.Add(Loc.T("{0}: não está instalado.", nome)); continue; }
            if (d is null) { r.Ignorados.Add(Loc.T("{0}: fora do catálogo do Tosco; não é removido.", nome)); continue; }
            if (d.Grupo == AppGrupo.Protegido || alvos.Any(a => !Elegivel(a, d)))
            { r.Ignorados.Add(Loc.T("{0}: protegido pelo sistema; não é removido.", _catalogo.Nome(d, Loc.Lang))); continue; }

            if (simular) { r.Removidos.Add(_catalogo.Nome(d, Loc.Lang)); continue; }

            bool falhou = false;
            foreach (var a in alvos)
            {
                var op = _fonte.Remover(a.PacoteCompleto);
                if (!op.Ok) { r.Erros.Add($"{_catalogo.Nome(d, Loc.Lang)}: {op.Erro}"); falhou = true; continue; }
                Registrar(new RegistroApp { Pacote = a.Nome, Nome = _catalogo.Nome(d, "pt-BR"), PacoteCompleto = a.PacoteCompleto, Familia = a.Familia, Local = a.Local, RemovidoEm = DateTime.UtcNow });
            }
            if (!falhou) r.Removidos.Add(_catalogo.Nome(d, Loc.Lang));
        }
        return r;
    }

    // ---------- registro do que foi removido ----------
    public List<RegistroApp> Removidos()
    {
        lock (_gate)
        {
            try
            {
                if (!File.Exists(_registroPath)) return new();
                return JsonSerializer.Deserialize<List<RegistroApp>>(File.ReadAllText(_registroPath)) ?? new();
            }
            catch { return new(); }
        }
    }

    private void Registrar(RegistroApp e)
    {
        lock (_gate)
        {
            var lista = Removidos();
            lista.RemoveAll(x => x.PacoteCompleto.Equals(e.PacoteCompleto, StringComparison.OrdinalIgnoreCase));
            lista.Add(e);
            Gravar(lista);
        }
    }

    private void Gravar(List<RegistroApp> lista)
    {
        var dir = Path.GetDirectoryName(_registroPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var tmp = _registroPath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(lista, Json));
        File.Move(tmp, _registroPath, true);
    }

    /// <summary>Reinstala (registra de novo) um app removido pelo Tosco, quando os arquivos ainda existem no PC.</summary>
    public AppOperacao Reinstalar(string pacote)
    {
        var reg = Removidos().Where(x => x.Pacote.Equals(pacote, StringComparison.OrdinalIgnoreCase)).ToList();
        if (reg.Count == 0) return new(false, Loc.T("Este aplicativo não está no registro de remoções do Tosco."));
        if (string.IsNullOrWhiteSpace(reg[^1].Local)) return new(false, Loc.T("Os arquivos do aplicativo não estão mais no PC. Reinstale pela Microsoft Store."));
        var op = _fonte.Reinstalar(reg[^1].Local!);
        if (op.Ok)
            lock (_gate) { var l = Removidos(); l.RemoveAll(x => x.Pacote.Equals(pacote, StringComparison.OrdinalIgnoreCase)); Gravar(l); }
        return op;
    }

    /// <summary>Família do pacote removido (para abrir a página da Microsoft Store); null se o Tosco não removeu esse app.</summary>
    public string? FamiliaRemovida(string pacote) =>
        Removidos().LastOrDefault(x => x.Pacote.Equals(pacote, StringComparison.OrdinalIgnoreCase))?.Familia;

    /// <summary>Descarta uma entrada do registro (ex.: já reinstalado pela Store).</summary>
    public void EsquecerRemocao(string pacote)
    {
        lock (_gate) { var l = Removidos(); l.RemoveAll(x => x.Pacote.Equals(pacote, StringComparison.OrdinalIgnoreCase)); Gravar(l); }
    }
}
