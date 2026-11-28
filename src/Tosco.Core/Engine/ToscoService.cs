using Tosco.Core.Backup;
using Tosco.Core.Booster;
using Tosco.Core.Diagnostics;
using Tosco.Core.Diff;
using Tosco.Core.Hardware;
using Tosco.Core.Models;
using Tosco.Core.Profiles;

namespace Tosco.Core.Engine;

/// <summary>
/// Fachada usada pela UI: monta o estado real (Verify-on-Load), aplica filtros de hardware/anti-cheat
/// também no momento de aplicar (defesa no backend, não só na UI) e expõe backup, diff, booster e diagnósticos.
/// </summary>
public sealed class ToscoService
{
    private readonly RegistryAccessor _reg;
    private readonly ICommandRunner _runner;
    private readonly TweakEngine _engine;
    private readonly ActionExecutor _exec;
    private readonly GameBoosterService _booster;

    public IReadOnlyList<TweakDefinition> Catalogo { get; }
    public HardwareProfile Hardware { get; }
    public BackupStore Backup { get; }

    public ToscoService(IReadOnlyList<TweakDefinition> catalogo, HardwareProfile hardware, RegistryAccessor reg,
                        ICommandRunner runner, BackupStore backup, GameBoosterService? booster = null)
    {
        Catalogo = catalogo;
        Hardware = hardware;
        _reg = reg;
        _runner = runner;
        Backup = backup;
        _engine = new TweakEngine(reg, runner, backup);
        _exec = new ActionExecutor(reg, runner);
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
            tweaks = visiveis,
            ocultos_hardware = ocultosHardware,
            ocultos_anticheat = ocultosAntiCheat,
            modo_seguro_anticheat = modoSeguroAntiCheat,
            backup_entradas = Backup.Count,
            backup_caminho = Backup.FilePath
        };
    }

    private (TweakDefinition? tweak, string? erro) Resolver(string id, bool modoSeguro)
    {
        var t = Catalogo.FirstOrDefault(x => x.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
        if (t is null) return (null, Loc.T("Tweak desconhecido: {0}", id));
        if (!TweakFilter.IsAllowedInAntiCheatMode(t, modoSeguro))
            return (null, Loc.T("'{0}' está bloqueado pelo Modo Seguro Anti-Cheat (altera HVCI/VBS/TPM/DEP/CFG/testsigning). Desative o modo para aplicar.", CatalogI18n.Titulo(t)));
        if (!TweakFilter.MatchesHardware(t, Hardware))
            return (null, Loc.T("'{0}' não é compatível com o hardware/versão do Windows detectado.", CatalogI18n.Titulo(t)));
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

    // ---------- Game Booster ----------
    public object BoosterPlanejar() => _booster.Planejar();
    public object BoosterExecutar(IEnumerable<string> processos) => _booster.Executar(processos);

    public object BoosterJogos() => _booster.Jogos;
    public object BoosterAdicionarJogo(string exe) { _booster.AdicionarJogo(exe); return _booster.Jogos; }
    public object BoosterRemoverJogo(string exe) { _booster.RemoverJogo(exe); return _booster.Jogos; }
    /// <summary>No Modo Seguro Anti-Cheat o processo do jogo não é tocado (só apps de fundo e Standby).</summary>
    public object BoosterSessaoIniciar(bool modoSeguro) => _booster.IniciarSessao(tocarProcessoDoJogo: !modoSeguro);
    public object BoosterSessaoEncerrar() => _booster.EncerrarSessao();
    public object BoosterSessaoStatus() => _booster.Tick();

    // ---------- Perfis ----------
    private ProfileService? _perfis;
    public ProfileService Perfis => _perfis ??= new ProfileService(this);
}
