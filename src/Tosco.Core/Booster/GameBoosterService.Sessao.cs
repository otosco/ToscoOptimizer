using System.Diagnostics;
using System.Text.Json;
using Tosco.Core.Diagnostics;

namespace Tosco.Core.Booster;

public sealed record JogoAtivo(string Processo, int Pid, string PrioridadeOriginal, bool PrioridadeAplicada);

public sealed record SessaoStatus(bool Ativa, bool TocaProcessoDoJogo, IReadOnlyList<JogoAtivo> Jogos, int AppsIsoladosNoFundo,
                                  string TopologiaDescricao, IReadOnlyList<string> Eventos,
                                  bool TimerPedido = false, bool TimerAtivo = false, double TimerAtualMs = 0);

/// <summary>
/// Game Booster em tempo real (sessão). Ao detectar um executável da lista: prioridade High no jogo, afinidade nos
/// P-Cores/CCD0 para o jogo e nos E-Cores/demais CCDs para apps pesados de fundo e limpeza da Standby List.
/// Tudo é revertido quando o jogo fecha ou a sessão é encerrada. Nada é persistente no sistema.
/// Opcionalmente (toggle), pede resolução de timer de 0,5 ms enquanto houver jogo ativo; o pedido é do processo do Tosco,
/// é devolvido ao fim do jogo/sessão e o Windows o desfaz sozinho se o app fechar.
/// </summary>
public sealed partial class GameBoosterService
{
    private readonly IProcessControl _control;
    private readonly ITopologyProvider _topoProvider;
    private readonly IMemoryTools _memoria;
    private readonly string? _jogosPath;
    private readonly List<string> _jogos;
    private readonly object _sessLock = new();
    private readonly ITimerResolution _timerRes;
    /// <summary>0,5 ms em unidades de 100 ns (valor aceito por NtSetTimerResolution).</summary>
    public const uint TimerAlvo100ns = 5000;
    private bool _timerQuer;
    private bool _timerAtivo;
    private double _timerAtualMs;

    private bool _ativa;
    private bool _tocarJogo = true;
    private Topologia? _topo;
    private Timer? _timer;
    private readonly Dictionary<int, (string Nome, EstadoProcesso? Original, bool Aplicado)> _jogosAtivos = new();
    private readonly Dictionary<int, (string Nome, EstadoProcesso Original)> _isolados = new();
    private readonly List<string> _eventos = new();

    public static readonly IReadOnlyList<string> JogosPadrao = new[]
    {
        "cs2.exe", "VALORANT-Win64-Shipping.exe", "FortniteClient-Win64-Shipping.exe", "r5apex.exe"
    };

    public static string JogosPathPadrao => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ToscoOptimizer", "games.json");

    // ---------- Lista editável ----------
    public IReadOnlyList<string> Jogos { get { lock (_sessLock) return _jogos.ToList(); } }

    public static string Normalizar(string exe)
    {
        exe = Path.GetFileName((exe ?? "").Trim().Trim('"'));
        return exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? exe : exe + ".exe";
    }

    public bool AdicionarJogo(string exe)
    {
        var limpo = (exe ?? "").Trim().Trim('"');
        if (limpo.Length == 0 || limpo.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            throw new ArgumentException(Loc.T("Nome de executável inválido: {0}", exe));
        var n = Normalizar(limpo);
        if (Protegidos.Contains(Path.GetFileNameWithoutExtension(n))) throw new ArgumentException(Loc.T("'{0}' é um processo protegido e não pode ser tratado como jogo.", n));
        lock (_sessLock)
        {
            if (_jogos.Contains(n, StringComparer.OrdinalIgnoreCase)) return false;
            _jogos.Add(n);
            SalvarJogos();
            return true;
        }
    }

    public bool RemoverJogo(string exe)
    {
        var n = Normalizar(exe);
        lock (_sessLock)
        {
            int removidos = _jogos.RemoveAll(j => j.Equals(n, StringComparison.OrdinalIgnoreCase));
            if (removidos > 0) SalvarJogos();
            return removidos > 0;
        }
    }

    private List<string> CarregarJogos()
    {
        try
        {
            if (_jogosPath != null && File.Exists(_jogosPath))
            {
                var lista = JsonSerializer.Deserialize<List<string>>(File.ReadAllText(_jogosPath));
                if (lista != null) return lista.Where(s => !string.IsNullOrWhiteSpace(s)).Select(Normalizar).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            }
        }
        catch { /* arquivo corrompido: volta ao padrão */ }
        return JogosPadrao.ToList();
    }

    private void SalvarJogos()
    {
        if (_jogosPath == null) return;
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_jogosPath))!);
        File.WriteAllText(_jogosPath, JsonSerializer.Serialize(_jogos, new JsonSerializerOptions { WriteIndented = true }));
    }

    // ---------- Sessão ----------
    /// <param name="tocarProcessoDoJogo">false (Modo Seguro Anti-Cheat): não abre handle no processo do jogo; só isola apps de fundo e limpa Standby.</param>
    /// <param name="intervaloMs">Intervalo do monitor automático; 0 desativa o timer (use <see cref="Tick"/> manualmente).</param>
    /// <param name="resolucaoTimer">true: mantém o timer em 0,5 ms só enquanto um jogo da lista estiver aberto (opcional; ganho real varia por versão do Windows/CPU).</param>
    public SessaoStatus IniciarSessao(bool tocarProcessoDoJogo = true, int intervaloMs = 2000, bool resolucaoTimer = false)
    {
        lock (_sessLock)
        {
            if (_ativa) return StatusLocked();
            _ativa = true;
            _tocarJogo = tocarProcessoDoJogo;
            _timerQuer = resolucaoTimer;
            if (resolucaoTimer) Log(Loc.T("Timer de 0,5 ms ativado para esta sessão: será pedido só enquanto um jogo estiver aberto e devolvido ao Windows quando ele fechar."));
            _topo = _topoProvider.Detectar();
            Log(Loc.T("Sessão iniciada. Monitorando: {0}.", string.Join(", ", _jogos)));
            Log(_topo is null
                ? Loc.T("Topologia: CPU homogênea (sem P/E-Cores nem múltiplos CCDs). Afinidade não será alterada.")
                : Loc.T("Topologia: {0}.", _topo.Descricao));
            if (!tocarProcessoDoJogo) Log(Loc.T("Modo Seguro Anti-Cheat: o processo do jogo NÃO será tocado (sem prioridade/afinidade nele)."));
            if (intervaloMs > 0) _timer = new Timer(_ => { try { Tick(); } catch { /* próximo ciclo tenta de novo */ } }, null, intervaloMs, intervaloMs);
            TickLocked();
            return StatusLocked();
        }
    }

    public SessaoStatus Tick()
    {
        lock (_sessLock) { if (_ativa) TickLocked(); return StatusLocked(); }
    }

    public SessaoStatus Status() { lock (_sessLock) return StatusLocked(); }

    public SessaoStatus EncerrarSessao()
    {
        lock (_sessLock)
        {
            if (!_ativa) return StatusLocked();
            _timer?.Dispose();
            _timer = null;
            foreach (var (pid, g) in _jogosAtivos.ToList())
                if (g.Aplicado && g.Original != null) Restaurar(pid, g.Nome, g.Original, Loc.T("jogo"));
            _jogosAtivos.Clear();
            RestaurarIsolados(Loc.T("sessão encerrada"));
            LiberarTimer();
            _timerQuer = false;
            _ativa = false;
            Log(Loc.T("Sessão encerrada: prioridades e afinidades restauradas."));
            return StatusLocked();
        }
    }

    public void Dispose() => EncerrarSessao();

    private bool EhJogo(string nomeProcesso) =>
        _jogos.Any(j => string.Equals(Path.GetFileNameWithoutExtension(j), nomeProcesso, StringComparison.OrdinalIgnoreCase));

    private void TickLocked()
    {
        var procs = _source.Listar();
        var vivos = new HashSet<int>(procs.Select(p => p.Pid));

        // 1) Jogos que fecharam: nada a restaurar no processo (já morreu); marca o evento.
        foreach (var pid in _jogosAtivos.Keys.Where(k => !vivos.Contains(k)).ToList())
        {
            Log(Loc.T("{0} (PID {1}) fechou.", _jogosAtivos[pid].Nome, pid));
            _jogosAtivos.Remove(pid);
        }
        foreach (var pid in _isolados.Keys.Where(k => !vivos.Contains(k)).ToList()) _isolados.Remove(pid);

        // 2) Novos jogos.
        bool novoJogo = false;
        foreach (var p in procs.Where(p => EhJogo(p.Nome) && !_jogosAtivos.ContainsKey(p.Pid)))
        {
            var original = _control.Ler(p.Pid);
            bool aplicado = false;
            if (_tocarJogo)
            {
                try
                {
                    _control.Definir(p.Pid, ProcessPriorityClass.High, _topo?.MascaraPreferida);
                    aplicado = true;
                    Log(Loc.T("{0} (PID {1}): prioridade High", p.Nome, p.Pid) + (_topo != null ? Loc.T(" e afinidade 0x{0:X}.", _topo.MascaraPreferida) : "."));
                }
                catch (Exception ex)
                {
                    Log(Loc.T("{0} (PID {1}): não foi possível ajustar o processo ({2}). Anti-cheats podem bloquear isso; nada foi alterado nele.", p.Nome, p.Pid, ex.Message));
                }
            }
            else Log(Loc.T("{0} (PID {1}) detectado; processo preservado (Modo Seguro Anti-Cheat).", p.Nome, p.Pid));
            _jogosAtivos[p.Pid] = (p.Nome, original, aplicado);
            novoJogo = true;
        }

        // 3) Com jogo ativo: isola apps pesados de fundo nos núcleos secundários.
        if (_jogosAtivos.Count > 0 && _topo != null && _topo.MascaraSecundaria != 0)
        {
            foreach (var p in procs)
            {
                if (_isolados.ContainsKey(p.Pid) || EhJogo(p.Nome) || Protegidos.Contains(p.Nome)) continue;
                if (!Conhecidos.TryGetValue(p.Nome, out var info) || !info.Recomendado) continue;
                var orig = _control.Ler(p.Pid);
                if (orig is null) continue;
                try
                {
                    _control.Definir(p.Pid, null, _topo.MascaraSecundaria);
                    _isolados[p.Pid] = (p.Nome, orig);
                    Log(Loc.T("{0} (PID {1}) isolado nos núcleos secundários (0x{2:X}).", p.Nome, p.Pid, _topo.MascaraSecundaria));
                }
                catch (Exception ex) { Log(Loc.T("{0} (PID {1}): não isolado ({2}).", p.Nome, p.Pid, ex.Message)); }
            }
        }

        // 4) Jogo(s) acabaram: devolve os apps de fundo e o timer.
        if (_jogosAtivos.Count == 0 && _isolados.Count > 0) RestaurarIsolados(Loc.T("jogo fechado"));
        if (_jogosAtivos.Count == 0) LiberarTimer();
        else if (_timerQuer && !_timerAtivo) AplicarTimer();

        // 5) Standby List: uma vez por jogo novo.
        if (novoJogo)
        {
            var antes = _memoria.Ler();
            var (ok, msg) = _memoria.LimparStandby();
            var depois = ok ? _memoria.Ler() : antes;
            Log(ok ? Loc.T("Standby List limpa (~{0:0} MB liberados).", Math.Max(0, (antes?.StandbyMb ?? 0) - (depois?.StandbyMb ?? 0))) : Loc.T("Standby List não limpa: {0}", msg));
        }
    }

    private void AplicarTimer()
    {
        var atual = _timerRes.Solicitar(TimerAlvo100ns);
        if (atual is null)
        {
            _timerQuer = false; // não insiste a cada ciclo
            Log(Loc.T("Timer: o Windows recusou o pedido de 0,5 ms; nada foi alterado."));
            return;
        }
        _timerAtivo = true;
        _timerAtualMs = Math.Round(atual.Value / 10000.0, 3);
        Log(Loc.T("Timer de 0,5 ms pedido (resolução em vigor agora: {0:0.###} ms). No Windows 10 2004+ e no 11 o pedido vale por processo, então o efeito no jogo é limitado e varia por versão do Windows e CPU.", _timerAtualMs));
    }

    private void LiberarTimer()
    {
        if (!_timerAtivo) return;
        _timerRes.Liberar();
        _timerAtivo = false;
        _timerAtualMs = 0;
        Log(Loc.T("Timer devolvido ao padrão do Windows."));
    }

    private void RestaurarIsolados(string motivo)
    {
        foreach (var (pid, g) in _isolados.ToList())
            Restaurar(pid, g.Nome, g.Original, Loc.T("app de fundo ({0})", motivo));
        _isolados.Clear();
    }

    private void Restaurar(int pid, string nome, EstadoProcesso original, string papel)
    {
        try
        {
            _control.Definir(pid, original.Prioridade, original.Afinidade);
            Log(Loc.T("{0} (PID {1}) [{2}]: valores originais restaurados.", nome, pid, papel));
        }
        catch (Exception ex) { Log(Loc.T("{0} (PID {1}) [{2}]: não restaurado ({3}); provavelmente já encerrou.", nome, pid, papel, ex.Message)); }
    }

    private SessaoStatus StatusLocked() => new(
        _ativa, _tocarJogo,
        _jogosAtivos.Select(kv => new JogoAtivo(kv.Value.Nome, kv.Key, kv.Value.Original?.Prioridade.ToString() ?? Loc.T("desconhecida"), kv.Value.Aplicado)).ToList(),
        _isolados.Count,
        _topo?.Descricao ?? Loc.T("CPU homogênea ou não detectada (afinidade não alterada)"),
        _eventos.ToList(), _timerQuer, _timerAtivo, _timerAtualMs);

    private void Log(string msg)
    {
        _eventos.Add($"{DateTime.Now:HH:mm:ss} {msg}");
        if (_eventos.Count > 100) _eventos.RemoveRange(0, _eventos.Count - 100);
    }
}
