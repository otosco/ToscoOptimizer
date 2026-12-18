using Tosco.Core.Backup;
using Tosco.Core.Booster;
using Tosco.Core.Diagnostics;
using Tosco.Core.Diff;
using Tosco.Core.Hardware;
using Tosco.Core.Measure;
using Tosco.Core.Models;
using Tosco.Core.Nvidia;
using Tosco.Core.Profiles;
using Tosco.Core.Report;

namespace Tosco.Core.Engine;

/// <summary>
/// Fachada usada pela UI: monta o estado real (Verify-on-Load), aplica filtros de hardware/anti-cheat
/// também no momento de aplicar (defesa no backend, não só na UI) e expõe backup, diff, booster e diagnósticos.
/// </summary>
/// <summary>Resumo da seção Driver NVIDIA para a UI.</summary>
public sealed record NvidiaInfo(
    [property: System.Text.Json.Serialization.JsonPropertyName("disponivel")] bool Disponivel,
    [property: System.Text.Json.Serialization.JsonPropertyName("motivo")] string? Motivo,
    [property: System.Text.Json.Serialization.JsonPropertyName("gpu")] string Gpu,
    [property: System.Text.Json.Serialization.JsonPropertyName("driver")] string Driver);

public sealed class ToscoService
{
    private readonly RegistryAccessor _reg;
    private readonly ICommandRunner _runner;
    private readonly TweakEngine _engine;
    private readonly ActionExecutor _exec;
    private readonly GameBoosterService _booster;
    private readonly INvApiDrs _nv;

    public IReadOnlyList<TweakDefinition> Catalogo { get; }
    public HardwareProfile Hardware { get; }
    public BackupStore Backup { get; }

    private readonly ISystemProbe? _probeInjetado;
    private MedicaoService? _medInjetado;

    public ToscoService(IReadOnlyList<TweakDefinition> catalogo, HardwareProfile hardware, RegistryAccessor reg,
                        ICommandRunner runner, BackupStore backup, GameBoosterService? booster = null, INvApiDrs? nv = null,
                        ISystemProbe? probe = null, MedicaoService? medicoes = null)
    {
        _probeInjetado = probe;
        _medInjetado = medicoes;
        _nv = nv ?? new NvApiIndisponivel();
        Catalogo = catalogo;
        Hardware = hardware;
        _reg = reg;
        _runner = runner;
        Backup = backup;
        _engine = new TweakEngine(reg, runner, backup, _nv);
        _exec = new ActionExecutor(reg, runner, _nv);
        _booster = booster ?? new GameBoosterService(jogosPath: GameBoosterService.JogosPathPadrao);
    }

    public static string CustomTweaksPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ToscoOptimizer", "custom_tweaks.json");

    /// <summary>Estado completo para a UI. Sempre lê o Windows real; nunca confia em arquivo local.</summary>
    public object GetState(bool modoSeguroAntiCheat)
    {
        var visiveis = new List<object>();
        int ocultosHardware = 0, ocultosAntiCheat = 0;
        var antiCheats = AntiCheatDetector.Detectar(_reg);
        foreach (var t in Catalogo)
        {
            if (!TweakFilter.MatchesHardware(t, Hardware)) { ocultosHardware++; continue; }
            if (!TweakFilter.IsAllowedInAntiCheatMode(t, modoSeguroAntiCheat)) { ocultosAntiCheat++; continue; }
            var v = _engine.Verify(t);
            visiveis.Add(new { tweak = CatalogI18n.Localizar(t), estado = v.Estado.ToString(), condicoes = v.Condicoes, avisos = PreChecks.Avisos(t, Hardware, antiCheats) });
        }
        return new
        {
            anticheats_detectados = antiCheats,
            hardware = Hardware,
            nvidia = EstadoNvidia(),
            tweaks = visiveis,
            ocultos_hardware = ocultosHardware,
            ocultos_anticheat = ocultosAntiCheat,
            modo_seguro_anticheat = modoSeguroAntiCheat,
            backup_entradas = Backup.Count,
            backup_caminho = Backup.FilePath
        };
    }

    /// <summary>
    /// Seção "Driver NVIDIA": GPU e driver detectados + se a NvAPI está disponível. Quando não está, o motivo honesto
    /// (sem GPU NVIDIA, sem nvapi64.dll ou falha ao iniciar) e a seção fica desativada, sem erro.
    /// </summary>
    public NvidiaInfo EstadoNvidia()
    {
        bool temGpu = Hardware.BuildTags().Contains("gpu_nvidia");
        if (!temGpu)
            return new NvidiaInfo(false, Loc.T("Nenhuma GPU NVIDIA foi detectada neste PC."), "", "");
        var disp = _nv.Disponibilidade == NvApiDisponibilidade.Disponivel;
        return new NvidiaInfo(disp, disp ? null : _nv.MotivoIndisponivel, Hardware.NvidiaGpu, Hardware.NvidiaDriver);
    }

    private (TweakDefinition? tweak, string? erro) Resolver(string id, bool modoSeguro)
    {
        var t = Catalogo.FirstOrDefault(x => x.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
        if (t is null) return (null, Loc.T("Tweak desconhecido: {0}", id));
        if (!TweakFilter.IsAllowedInAntiCheatMode(t, modoSeguro))
            return (null, Loc.T("'{0}' está bloqueado pelo Modo Seguro Anti-Cheat (altera HVCI/VBS/TPM/DEP/CFG/testsigning). Desative o modo para aplicar.", CatalogI18n.Titulo(t)));
        if (!TweakFilter.MatchesHardware(t, Hardware))
            return (null, Loc.T("'{0}' não é compatível com o hardware/versão do Windows detectado.", CatalogI18n.Titulo(t)));
        if (t.Aplicar.Any(a => a.Tipo == "nvapi_drs") && EstadoNvidia() is { Disponivel: false } nvi)
            return (null, Loc.T("'{0}' está indisponível: {1}", CatalogI18n.Titulo(t), nvi.Motivo));
        return (t, null);
    }

    public object Aplicar(string id, bool modoSeguro)
    {
        var (t, erro) = Resolver(id, modoSeguro);
        if (t is null) return new { ok = false, erros = new[] { erro! }, detalhes = Array.Empty<string>() };
        var r = _engine.Apply(t);
        var v = _engine.Verify(t);
        return new { ok = r.Ok, erros = r.Erros, detalhes = r.Detalhes, estado = v.Estado.ToString(), requer_reinicio = t.RequerReinicio };
    }

    public object Reverter(string id, bool modoSeguro)
    {
        // Reverter é sempre permitido (devolve ao original), mesmo no Modo Seguro.
        var t = Catalogo.FirstOrDefault(x => x.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
        if (t is null) return new { ok = false, erros = new[] { Loc.T("Tweak desconhecido: {0}", id) }, detalhes = Array.Empty<string>() };
        var r = _engine.Revert(t);
        var v = _engine.Verify(t);
        return new { ok = r.Ok, erros = r.Erros, detalhes = r.Detalhes, estado = v.Estado.ToString(), requer_reinicio = t.RequerReinicio };
    }

    public object RestaurarFabrica()
    {
        var r = RestaurarFabricaTipado();
        return new { ok = r.Ok, erros = r.Erros, detalhes = r.Detalhes, restaurados = r.Alteracoes };
    }

    // ---------- API tipada (usada por perfis e CLI) ----------
    public OperationResult RestaurarFabricaTipado() => _engine.RestoreFactory();

    public TweakDefinition? Buscar(string id) => Catalogo.FirstOrDefault(x => x.Id.Equals(id, StringComparison.OrdinalIgnoreCase));

    /// <summary>Estado real atual (lê o Windows).</summary>
    public TweakState Estado(TweakDefinition t) => _engine.Verify(t).Estado;

    public (OperationResult Resultado, string? Bloqueio) AplicarTipado(string id, bool modoSeguro)
    {
        var (t, erro) = Resolver(id, modoSeguro);
        if (t is null) return (new OperationResult(), erro);
        return (_engine.Apply(t), null);
    }

    public OperationResult ReverterTipado(TweakDefinition t) => _engine.Revert(t);

    public object Diagnosticos() => Diag.Executar();

    /// <summary>Análise honesta do Dashboard: onde está o maior ganho real neste PC.</summary>
    public object Dashboard()
    {
        var estados = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var t in Catalogo.Where(x => TweakFilter.MatchesHardware(x, Hardware)))
        {
            try { estados[t.Id] = _engine.Verify(t).Estado.ToString(); } catch { /* leitura falhou: ignora */ }
        }
        var achados = DashboardAnalyzer.Analisar(Hardware, Diag.Executar(), estados);
        return new { achados, total_tweaks = Catalogo.Count, ativos = estados.Count(e => e.Value == "Ativo") };
    }

    /// <summary>
    /// Cria um ponto de restauração do Windows (Checkpoint-Computer). O Windows limita a 1 ponto a cada 24h por padrão;
    /// nesse caso o retorno informa isso em vez de falhar silenciosamente.
    /// </summary>
    public object CriarPontoRestauracao()
    {
        // Checkpoint-Computer pode levar bem mais que o timeout padrão de 30 s do runner.
        ICommandRunner runner = _runner is ProcessCommandRunner ? new ProcessCommandRunner(180_000) : _runner;
        var r = RestorePoint.Criar(runner);
        return new { ok = r.Ok, mensagem = r.Mensagem };
    }

    private DiagnosticsService? _diag;
    private DiagnosticsService Diag => _diag ??= new DiagnosticsService(_reg, _runner);

    // ---------- Diagnóstico & limpeza rápida ----------
    public object DiagTimer() => (object?)Diag.LerTimerResolution() ?? new { indisponivel = true };
    public object DiagMemoria() => (object?)Diag.LerMemoria() ?? new { indisponivel = true };
    public object DiagLimparStandby() => Diag.LimparStandby();
    public object DiagMedirCaches() => Diag.MedirCaches();
    public object DiagLimparCaches(IEnumerable<string>? ids) => Diag.LimparCaches(ids);
    public object DiagTestarRede(int amostras) => Diag.TestarRede(amostras);

    // ---------- Extrator de tweaks / Detector de placebos ----------
    private SnapshotDiffService? _snapSvc;
    private SistemaSnapshot? _snapAntes;
    private AnaliseSnapshot? _analise;
    private int _ignoradasDepois;
    private SnapshotDiffService SnapSvc => _snapSvc ??= new SnapshotDiffService(_reg, _runner);

    public object SnapshotIniciar()
    {
        _snapAntes = SnapSvc.Capturar();
        _analise = null;
        return new { ok = true, valores = _snapAntes.Registro.Valores.Count, bcd = _snapAntes.Bcd.Count, raizes = SnapshotDiffService.RaizesPadrao.Count, ignoradas = _snapAntes.ChavesIgnoradas };
    }

    public object SnapshotDiff()
    {
        if (_snapAntes is null)
            return new { ok = false, erro = Loc.T("Nenhum snapshot inicial. Capture um antes de comparar."), mudancas = Array.Empty<object>(), validas = Array.Empty<object>(), placebos = Array.Empty<object>() };
        var depois = SnapSvc.Capturar();
        _ignoradasDepois = depois.ChavesIgnoradas;
        _analise = SnapshotDiffService.Analisar(_snapAntes, depois);
        object Map(ChaveExtraida c) => new
        {
            chave = c.Chave, origem = c.Origem, tipo = c.Tipo.ToString(), local = c.Local, nome = c.Nome, valorTipo = c.ValorTipo,
            antes = c.Antes, depois = c.Depois, classe = c.Classe, motivo = c.Motivo
        };
        return new
        {
            ok = true,
            erro = (string?)null,
            mudancas = _analise.Validas.Concat(_analise.Placebos).Concat(_analise.Informativas).Select(Map).ToList(),
            validas = _analise.Validas.Select(Map).ToList(),
            placebos = _analise.Placebos.Select(Map).ToList(),
            informativas = _analise.Informativas.Select(Map).ToList(),
            ignoradas = _ignoradasDepois,
            ruido_descartado = _analise.RuidoDescartado,
            total_bruto = _analise.TotalBruto
        };
    }

    public object SnapshotExportar(IEnumerable<string>? chaves)
    {
        if (_analise is null) return new { ok = false, erro = Loc.T("Execute a comparação antes de exportar.") };
        try
        {
            var r = SnapshotDiffService.Exportar(_analise, CustomTweaksPath, chaves);
            return new { ok = true, erro = (string?)null, caminho = r.Caminho, adicionados = r.Adicionados, ja_existentes = r.JaExistentes, ids = r.Ids,
                         aviso = Loc.T("Reinicie o Tosco para carregar os novos toggles.") };
        }
        catch (Exception ex) { return new { ok = false, erro = ex.Message }; }
    }

    // ---------- Diagnóstico do sistema (somente leitura) ----------
    private ISystemProbe Probe => _probeInjetado ?? new WindowsSystemProbe(_reg, _runner, Hardware.Notebook);

    public AmbienteInfo Ambiente() => new(
        Hardware.WindowsNome, Hardware.WindowsBuild, Hardware.CpuNome, Hardware.CpuNucleos, Hardware.RamGb, Hardware.Gpus.ToList());

    /// <summary>Lê o estado real do PC e cruza com o catálogo: cada achado traz a ação sugerida e o veredito honesto (ganho/placebo/já aplicado).</summary>
    public RelatorioDiagnostico DiagnosticoSistema(bool modoSeguro)
    {
        var fatos = Probe.Coletar();
        var refs = new List<TweakRef>();
        foreach (var id in SistemaDiagnostico.IdsRelacionados)
        {
            var t = Buscar(id);
            if (t is null) continue;
            string estado;
            try { estado = _engine.Verify(t).Estado.ToString(); } catch { estado = TweakState.NaoAplicavel.ToString(); }
            refs.Add(new TweakRef(t.Id, CatalogI18n.Titulo(t), t.Classificacao, t.Risco, t.AnticheatSafe, estado,
                TweakFilter.MatchesHardware(t, Hardware), !TweakFilter.IsAllowedInAntiCheatMode(t, modoSeguro)));
        }
        return SistemaDiagnostico.Analisar(fatos, refs, Ambiente());
    }

    // ---------- Medição antes/depois ----------
    private MedicaoService Medicoes => _medInjetado ??= new MedicaoService(new MedicaoStore(), new RealBenchEnv(), tweaksAtivos: ContarAtivos);

    private int? ContarAtivos()
    {
        int n = 0;
        foreach (var t in Catalogo.Where(x => TweakFilter.MatchesHardware(x, Hardware)))
        {
            try { if (_engine.Verify(t).Estado == TweakState.Ativo) n++; } catch { /* leitura falhou: ignora */ }
        }
        return n;
    }

    public MedicaoDetalhe MedirLatencia(string? rotulo, bool salvar = true) => Detalhar(Medicoes.Medir(rotulo, null, salvar));

    public List<MedicaoDetalhe> MedicoesListar() => Medicoes.Store.Listar().Select(Detalhar).ToList();

    public bool MedicaoRemover(string id) => Medicoes.Store.Remover(id);

    public Comparacao? MedicoesComparar(string idAntes, string idDepois)
    {
        var a = Medicoes.Store.Obter(idAntes);
        var d = Medicoes.Store.Obter(idDepois);
        return a is null || d is null ? null : ComparadorMedicoes.Comparar(a, d);
    }

    public static MedicaoDetalhe Detalhar(Medicao m)
    {
        var itens = new List<MetricaLinha>();
        foreach (var v in m.Metricas)
        {
            var meta = Metricas.Meta(v.Id);
            if (meta is null) continue;
            itens.Add(new MetricaLinha(v.Id, Loc.Traduzir(meta.NomePt, Loc.Lang), Loc.Traduzir(meta.DescricaoPt, Loc.Lang), meta.Unidade, v.Valor, v.Erro, v.N, meta.MenorMelhor));
        }
        return new MedicaoDetalhe(m, itens, ComparadorMedicoes.Notas(m));
    }

    /// <summary>
    /// Exporta o diagnóstico atual (e, se informadas, a medição/comparação) para HTML e/ou Markdown no idioma ativo. Sem usuário, máquina ou caminhos.
    /// formato: html | md | ambos. Sem pasta, usa Documentos\Tosco Relatorios.
    /// </summary>
    public ExportacaoResultado ExportarRelatorio(string formato, string? pasta, string? idAntes, string? idDepois, bool modoSeguro, string versao)
    {
        try
        {
            var antes = string.IsNullOrWhiteSpace(idAntes) ? null : Medicoes.Store.Obter(idAntes);
            var depois = string.IsNullOrWhiteSpace(idDepois) ? null : Medicoes.Store.Obter(idDepois);
            var dados = new DadosRelatorio
            {
                Diagnostico = DiagnosticoSistema(modoSeguro),
                Antes = antes, Depois = depois, Versao = versao,
                Comparacao = antes is not null && depois is not null ? ComparadorMedicoes.Comparar(antes, depois) : null
            };
            return GravarRelatorio(dados, formato, pasta);
        }
        catch (Exception ex) { return new ExportacaoResultado(false, ex.Message, "", new List<string>()); }
    }

    /// <summary>Grava os arquivos. A pasta precisa ser um caminho absoluto; é criada se não existir.</summary>
    public static ExportacaoResultado GravarRelatorio(DadosRelatorio dados, string formato, string? pasta)
    {
        try
        {
            var dir = string.IsNullOrWhiteSpace(pasta)
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Tosco Relatorios")
                : pasta.Trim();
            if (!Path.IsPathRooted(dir)) return new ExportacaoResultado(false, Loc.T("Escolha uma pasta com caminho completo."), "", new List<string>());
            Directory.CreateDirectory(dir);
            var arquivos = new List<string>();
            var stamp = dados.Diagnostico.DataUtc;
            if (formato is "html" or "ambos")
            {
                var p = Path.Combine(dir, RelatorioExporter.NomeArquivo(stamp, "html"));
                File.WriteAllText(p, RelatorioExporter.Html(dados), new System.Text.UTF8Encoding(false));
                arquivos.Add(p);
            }
            if (formato is "md" or "ambos")
            {
                var p = Path.Combine(dir, RelatorioExporter.NomeArquivo(stamp, "md"));
                File.WriteAllText(p, RelatorioExporter.Markdown(dados), new System.Text.UTF8Encoding(false));
                arquivos.Add(p);
            }
            if (arquivos.Count == 0) return new ExportacaoResultado(false, Loc.T("Formato inválido: use html, md ou ambos."), dir, arquivos);
            return new ExportacaoResultado(true, "", dir, arquivos);
        }
        catch (Exception ex) { return new ExportacaoResultado(false, ex.Message, "", new List<string>()); }
    }

    // ---------- Game Booster ----------
    public object BoosterPlanejar() => _booster.Planejar();
    public object BoosterExecutar(IEnumerable<string> processos) => _booster.Executar(processos);

    public object BoosterJogos() => _booster.Jogos;
    public object BoosterAdicionarJogo(string exe) { _booster.AdicionarJogo(exe); return _booster.Jogos; }
    public object BoosterRemoverJogo(string exe) { _booster.RemoverJogo(exe); return _booster.Jogos; }
    /// <summary>No Modo Seguro Anti-Cheat o processo do jogo não é tocado (só apps de fundo e Standby).</summary>
    public object BoosterSessaoIniciar(bool modoSeguro, bool resolucaoTimer = false) => _booster.IniciarSessao(tocarProcessoDoJogo: !modoSeguro, resolucaoTimer: resolucaoTimer);
    /// <summary>Pré-checagem antes de jogar: hoje, só o aviso de uptime longo (reiniciar é uma das causas reais de melhora percebida).</summary>
    public object BoosterPreChecagem() => new { uptime = UptimeService.Atual() };
    /// <summary>Chamado ao fechar o app: devolve prioridades, afinidades e o timer pedidos pela sessão do Game Booster.</summary>
    public void EncerrarTudo() { try { _booster.EncerrarSessao(); } catch { /* o processo vai terminar de qualquer forma */ } }
    public object BoosterSessaoEncerrar() => _booster.EncerrarSessao();
    public object BoosterSessaoStatus() => _booster.Tick();

    // ---------- Pré-visualização (dry-run) ----------
    /// <summary>
    /// Lista, ajuste a ajuste, o que seria alterado ao aplicar ou reverter, sem escrever nada.
    /// modo: "aplicar" | "reverter". Respeita os mesmos bloqueios do aplicar real (anti-cheat, hardware, NVIDIA).
    /// </summary>
    public object Previsualizar(IEnumerable<string> ids, string modo, bool modoSeguro)
    {
        bool aplicar = !string.Equals(modo, "reverter", StringComparison.OrdinalIgnoreCase);
        var lista = new List<object>();
        int mudancas = 0, bloqueados = 0, semMudanca = 0;
        bool reinicio = false, logoff = false;
        foreach (var id in ids.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            string? bloqueio = null;
            TweakDefinition? t;
            if (aplicar) (t, bloqueio) = Resolver(id, modoSeguro);
            else { t = Buscar(id); if (t is null) bloqueio = Loc.T("Tweak desconhecido: {0}", id); }
            if (t is null)
            {
                bloqueados++;
                lista.Add(new { id, titulo = id, bloqueado = true, motivo = bloqueio, muda = false, itens = Array.Empty<object>() });
                continue;
            }
            var itens = _engine.Preview(t, aplicar);
            bool muda = itens.Any(i => i.Muda);
            if (muda) { mudancas++; reinicio |= t.RequerReinicio; logoff |= t.RequerLogoff; } else semMudanca++;
            lista.Add(new
            {
                id = t.Id, titulo = CatalogI18n.Titulo(t), bloqueado = false, motivo = (string?)null, muda,
                requer_reinicio = t.RequerReinicio, requer_logoff = t.RequerLogoff, itens
            });
        }
        return new { modo = aplicar ? "aplicar" : "reverter", tweaks = lista, com_mudanca = mudancas, sem_mudanca = semMudanca, bloqueados, requer_reinicio = reinicio, requer_logoff = logoff };
    }

    // ---------- Apps pré-instalados ----------
    /// <summary>Serviço de remoção de apps (injetado pela fábrica; null nos testes que não o usam).</summary>
    public Tosco.Core.Apps.AppsService? Apps { get; set; }

    // ---------- Perfis ----------
    private ProfileService? _perfis;
    public ProfileService Perfis => _perfis ??= new ProfileService(this);
}
