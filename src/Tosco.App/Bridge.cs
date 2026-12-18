using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using Tosco.Core;
using Tosco.Core.Backup;
using Tosco.Core.Bios;
using Tosco.Core.Engine;
using Tosco.Core.Hardware;
using Tosco.Core.Models;

namespace Tosco.App;

/// <summary>Ponte IPC: recebe {id, cmd, args} do WebView2 e devolve {id, ok, data|erro}.</summary>
public sealed class Bridge
{
    private static readonly JsonSerializerOptions JsonOut = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() },
        DefaultIgnoreCondition = JsonIgnoreCondition.Never
    };

    private readonly object _lock = new();
    private ToscoService? _service;
    private bool _modoSeguro = true; // padrão: Modo Seguro Anti-Cheat ligado
    private int _medindo;
    private readonly HashSet<string> _gerados = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Seletor de pasta fornecido pela janela (precisa rodar na thread de UI).</summary>
    public Func<string?>? EscolherPasta { get; set; }

    public static string TextoSeletorPasta() => Loc.T("Escolha a pasta onde salvar o relatório");

    private static string VersaoApp => typeof(Bridge).Assembly.GetName().Version?.ToString(3) ?? "";

    /// <summary>Abre/revela somente arquivos que o próprio Tosco acabou de gerar (a SPA não consegue executar caminhos arbitrários).</summary>
    private object AbrirGerado(string caminho, bool selecionar)
    {
        bool permitido;
        lock (_gerados) permitido = _gerados.Contains(caminho);
        if (!permitido || !File.Exists(caminho)) return new { ok = false };
        try
        {
            if (selecionar) System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", "/select,\"" + caminho + "\"") { UseShellExecute = true });
            else System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(caminho) { UseShellExecute = true });
            return new { ok = true };
        }
        catch { return new { ok = false }; }
    }

    /// <summary>Diálogos do host (precisam rodar na thread de UI): salvar JSON, abrir JSON e abrir a página da Microsoft Store.</summary>
    public Func<string, string, string?>? SalvarArquivo { get; set; }
    public Func<string, string?>? AbrirArquivoJson { get; set; }
    public Action<string>? AbrirUrlLoja { get; set; }

    private readonly object _initLock = new();
    private ToscoService Service
    {
        get
        {
            if (_service != null) return _service;
            lock (_initLock) return _service ??= ServiceFactory.Create();
        }
    }

    private Tosco.Core.Apps.AppsService AppsSvc => Service.Apps ?? throw new InvalidOperationException(Loc.T("Remoção de aplicativos indisponível nesta sessão."));

    private static readonly System.Text.RegularExpressions.Regex FamiliaValida = new(@"^[A-Za-z0-9._\-]{3,128}$", System.Text.RegularExpressions.RegexOptions.Compiled);

    private object PerfilExportar(List<string> ids, string nome)
    {
        string json;
        lock (_lock) json = Service.Perfis.Exportar(ids, nome, VersaoApp);
        var sugerido = "tosco-perfil.json";
        var caminho = SalvarArquivo?.Invoke(sugerido, Loc.T("Exportar perfil do Tosco"));
        if (string.IsNullOrEmpty(caminho)) return new { ok = false, cancelado = true, caminho = "", total = 0 };
        File.WriteAllText(caminho, json);
        lock (_gerados) _gerados.Add(caminho);
        return new { ok = true, cancelado = false, caminho, total = ids.Count };
    }

    private object PerfilImportar()
    {
        var caminho = AbrirArquivoJson?.Invoke(Loc.T("Importar perfil do Tosco"));
        if (string.IsNullOrEmpty(caminho)) return new { ok = false, cancelado = true };
        var info = new FileInfo(caminho);
        if (!info.Exists || info.Length > 1_000_000) throw new InvalidDataException(Loc.T("Perfil JSON inválido: {0}", Loc.T("vazio ou grande demais")));
        Core.Profiles.PerfilImportado r;
        lock (_lock) r = Service.Perfis.Importar(File.ReadAllText(caminho));
        return new { ok = true, cancelado = false, nome = r.Nome, descricao = r.Descricao, validos = r.Validos, desconhecidos = r.Desconhecidos, incompativeis = r.Incompativeis };
    }

    /// <summary>Links da tela Sobre: a SPA envia só uma chave; as URLs fixas ficam aqui (a SPA não consegue abrir endereços arbitrários).</summary>
    private static readonly Dictionary<string, string> LinksSobre = new(StringComparer.Ordinal)
    {
        ["github"] = "https://github.com/otosco/ToscoOptmZDebloatW11",
        ["licenca"] = "https://github.com/otosco/ToscoOptmZDebloatW11/blob/main/LICENSE",
        ["win11debloat"] = "https://github.com/Raphire/Win11Debloat",
        ["winutil"] = "https://github.com/ChrisTitusTech/winutil",
        ["atlas"] = "https://github.com/Atlas-OS/Atlas"
    };

    private object AbrirLink(string chave)
    {
        if (!LinksSobre.TryGetValue(chave, out var url) || AbrirUrlLoja is null) return new { ok = false };
        try { AbrirUrlLoja(url); return new { ok = true }; }
        catch { return new { ok = false }; }
    }

    private object AppsLoja(string pacote)
    {
        var familia = AppsSvc.FamiliaRemovida(pacote);
        if (familia is null || !FamiliaValida.IsMatch(familia) || AbrirUrlLoja is null) return new { ok = false };
        try { AbrirUrlLoja("ms-windows-store://pdp/?PFN=" + familia); return new { ok = true }; }
        catch { return new { ok = false }; }
    }

    public static string ReadEmbedded(string name)
    {
        using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name)
                      ?? throw new FileNotFoundException(Loc.T("Recurso embutido ausente: {0}", name));
        using var r = new StreamReader(s);
        return r.ReadToEnd();
    }

    public static byte[]? TryReadEmbeddedBytes(string name)
    {
        using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name);
        if (s is null) return null;
        using var ms = new MemoryStream();
        s.CopyTo(ms);
        return ms.ToArray();
    }

    /// <summary>Processa uma mensagem e retorna o JSON de resposta. Serializa acessos para evitar corridas no Registro.</summary>
    public string Handle(string messageJson)
    {
        string id = "";
        try
        {
            using var doc = JsonDocument.Parse(messageJson);
            var root = doc.RootElement;
            id = root.TryGetProperty("id", out var idEl) ? idEl.ToString() : "";
            var cmd = root.GetProperty("cmd").GetString() ?? "";
            var args = root.TryGetProperty("args", out var a) ? a : default;

            object? data;
            // Medição, exportação e seletor de pasta não entram na trava global: o teste dura ~10 s e o diálogo espera o usuário.
            if (cmd is "medirLatencia" or "exportarRelatorio" or "escolherPasta" or "perfilExportar" or "perfilImportar"
                or "appsListar" or "appsPrevisualizar" or "appsRemover" or "appsReinstalar" or "appsLoja" or "appsEsquecer" or "abrirLink") data = Dispatch(cmd, args);
            else lock (_lock) data = Dispatch(cmd, args);
            return JsonSerializer.Serialize(new { id, ok = true, data }, JsonOut);
        }
        catch (Exception ex)
        {
            return JsonSerializer.Serialize(new { id, ok = false, erro = ex.Message }, JsonOut);
        }
    }

    /// <summary>Ao fechar o app: encerra a sessão do Game Booster (restaura prioridades e devolve o timer).</summary>
    public void EncerrarSessao() { lock (_lock) _service?.EncerrarTudo(); }

    /// <summary>Extrai a referência de BIOS (PDF embutido) do idioma atual para %TEMP%\ToscoOptimizer e abre no visualizador padrão.</summary>
    private static object AbrirPdfBios()
    {
        var nome = $"BIOS_Reference.{Loc.Lang}.pdf";
        var bytes = TryReadEmbeddedBytes("bios/" + nome);
        if (bytes is null) return new { ok = false, caminho = "", mensagem = Loc.T("Referência de BIOS indisponível neste idioma.") };
        var dir = Path.Combine(Path.GetTempPath(), "ToscoOptimizer", "bios");
        Directory.CreateDirectory(dir);
        var caminho = Path.Combine(dir, nome);
        File.WriteAllBytes(caminho, bytes);
        try
        {
            using var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(caminho) { UseShellExecute = true });
            return new { ok = true, caminho, mensagem = "" };
        }
        catch
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("msedge.exe", "\"" + caminho + "\"") { UseShellExecute = true });
                return new { ok = true, caminho, mensagem = "" };
            }
            catch { return new { ok = false, caminho, mensagem = Loc.T("Nenhum visualizador de PDF abriu o arquivo. Abra manualmente: {0}", caminho) }; }
        }
    }

    private object? Dispatch(string cmd, JsonElement args)
    {
        string Str(string prop) => args.ValueKind == JsonValueKind.Object && args.TryGetProperty(prop, out var v) ? v.GetString() ?? "" : "";
        List<string>? StrList(string prop, bool allowNull = false)
        {
            if (args.ValueKind == JsonValueKind.Object && args.TryGetProperty(prop, out var arr) && arr.ValueKind == JsonValueKind.Array)
                return arr.EnumerateArray().Select(e => e.GetString()).Where(s => s != null).Select(s => s!).ToList();
            return allowNull ? null : new List<string>();
        }

        switch (cmd)
        {
            case "setIdioma":
                Loc.Lang = Str("idioma");
                return new { idioma = Loc.Lang };
            case "getState": return Service.GetState(_modoSeguro);
            case "setAntiCheat":
                _modoSeguro = args.ValueKind == JsonValueKind.Object && args.TryGetProperty("ativo", out var at) && at.GetBoolean();
                return Service.GetState(_modoSeguro);
            case "aplicar": return Service.Aplicar(Str("id"), _modoSeguro);
            case "reverter": return Service.Reverter(Str("id"), _modoSeguro);
            case "restaurarFabrica": return Service.RestaurarFabrica();
            case "diagnosticos": return Service.Diagnosticos();
            case "dashboard": return Service.Dashboard();
            case "criarRestauracao": return Service.CriarPontoRestauracao();
            case "snapshotIniciar": return Service.SnapshotIniciar();
            case "snapshotDiff": return Service.SnapshotDiff();
            case "snapshotExportar": return Service.SnapshotExportar(StrList("chaves", allowNull: true));
            case "boosterJogos": return Service.BoosterJogos();
            case "boosterAdicionarJogo": return Service.BoosterAdicionarJogo(Str("exe"));
            case "boosterRemoverJogo": return Service.BoosterRemoverJogo(Str("exe"));
            case "boosterSessaoIniciar":
                return Service.BoosterSessaoIniciar(_modoSeguro, args.ValueKind == JsonValueKind.Object && args.TryGetProperty("timer", out var tm) && tm.ValueKind == JsonValueKind.True);
            case "boosterPreChecagem": return Service.BoosterPreChecagem();
            case "boosterSessaoEncerrar": return Service.BoosterSessaoEncerrar();
            case "boosterSessaoStatus": return Service.BoosterSessaoStatus();
            case "diagTimer": return Service.DiagTimer();
            case "diagMemoria": return Service.DiagMemoria();
            case "diagLimparStandby": return Service.DiagLimparStandby();
            case "diagMedirCaches": return Service.DiagMedirCaches();
            case "diagLimparCaches": return Service.DiagLimparCaches(StrList("ids", allowNull: true));
            case "diagTestarRede": return Service.DiagTestarRede(args.ValueKind == JsonValueKind.Object && args.TryGetProperty("amostras", out var am) && am.TryGetInt32(out var nAm) ? nAm : 10);
            case "perfisListar": return Service.Perfis.PerfisProntos();
            case "perfilAplicar":
            {
                var perfil = Service.Perfis.Carregar(Str("perfil"));
                if (Service.Perfis.IdsDesconhecidos(perfil) is { Count: > 0 } desc) throw new InvalidOperationException(Loc.T("Ids inexistentes: {0}", string.Join(", ", desc)));
                perfil.ModoSeguroAntiCheat = perfil.ModoSeguroAntiCheat || _modoSeguro;
                var r = Service.Perfis.Aplicar(perfil);
                return new { ok = r.Ok, perfil = r.Perfil, aplicados = r.Aplicados, revertidos = r.Revertidos, ignorados = r.Ignorados, requer_reinicio = r.RequerReinicio, detalhes = r.Detalhes, erros = r.Erros };
            }
            case "previsualizar": return Service.Previsualizar(StrList("ids") ?? new(), Str("modo"), _modoSeguro);
            case "perfilExportar": return PerfilExportar(StrList("ids") ?? new(), Str("nome"));
            case "perfilImportar": return PerfilImportar();
            case "appsListar": return AppsSvc.Detectar();
            case "appsPrevisualizar": return AppsSvc.Previsualizar(StrList("pacotes") ?? new());
            case "appsRemover": return AppsSvc.Remover(StrList("pacotes") ?? new());
            case "appsReinstalar":
            {
                var op = AppsSvc.Reinstalar(Str("pacote"));
                return new { ok = op.Ok, erro = op.Erro };
            }
            case "appsLoja": return AppsLoja(Str("pacote"));
            case "sobre": return new { versao = VersaoApp };
            case "abrirLink": return AbrirLink(Str("chave"));
            case "appsEsquecer": AppsSvc.EsquecerRemocao(Str("pacote")); return new { ok = true };
            case "diagnosticoSistema": return Service.DiagnosticoSistema(_modoSeguro);
            case "medirLatencia":
            {
                if (Interlocked.Exchange(ref _medindo, 1) == 1) throw new InvalidOperationException(Loc.T("Já existe uma medição em andamento."));
                try { return Service.MedirLatencia(Str("rotulo")); }
                finally { Interlocked.Exchange(ref _medindo, 0); }
            }
            case "medicoesListar": return Service.MedicoesListar();
            case "medicaoRemover": return new { ok = Service.MedicaoRemover(Str("id")) };
            case "medicoesComparar": return new { comparacao = Service.MedicoesComparar(Str("antes"), Str("depois")) };
            case "escolherPasta": return new { pasta = EscolherPasta?.Invoke() };
            case "exportarRelatorio":
            {
                var r = Service.ExportarRelatorio(Str("formato") is { Length: > 0 } f ? f : "ambos", Str("pasta"), Str("antes"), Str("depois"), _modoSeguro, VersaoApp);
                lock (_gerados) foreach (var a in r.Arquivos) _gerados.Add(a);
                return r;
            }
            case "abrirArquivo": return AbrirGerado(Str("caminho"), selecionar: false);
            case "revelarArquivo": return AbrirGerado(Str("caminho"), selecionar: true);
            case "biosGuia": return BiosGuide.Analisar(new WmiBiosSource());
            case "biosAbrirPdf": return AbrirPdfBios();
            case "boosterPlanejar": return Service.BoosterPlanejar();
            case "boosterExecutar":
            {
                var lista = new List<string>();
                if (args.ValueKind == JsonValueKind.Object && args.TryGetProperty("processos", out var p) && p.ValueKind == JsonValueKind.Array)
                    foreach (var el in p.EnumerateArray()) if (el.GetString() is { } s) lista.Add(s);
                return Service.BoosterExecutar(lista);
            }
            default: throw new InvalidOperationException(Loc.T("Comando desconhecido: {0}", cmd));
        }
    }
}
