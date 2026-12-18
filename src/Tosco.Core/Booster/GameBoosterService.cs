using System.Diagnostics;

namespace Tosco.Core.Booster;

public sealed record BoosterCandidate(string Processo, string Descricao, int Instancias, double RamMb, bool RecomendadoFechar);

public sealed record BoosterResult(int Encerrados, long RamLiberadaMb, List<string> Falhas, List<string> Ignorados);

/// <summary>Fonte de processos em execução (abstração para testes).</summary>
public interface IProcessSource
{
    IReadOnlyList<(string Nome, int Pid, long RamBytes)> Listar();
    void Encerrar(int pid);
}

public sealed class SystemProcessSource : IProcessSource
{
    public IReadOnlyList<(string Nome, int Pid, long RamBytes)> Listar()
    {
        var list = new List<(string, int, long)>();
        foreach (var p in Process.GetProcesses())
        {
            try { list.Add((p.ProcessName, p.Id, p.WorkingSet64)); }
            catch { /* processo protegido/encerrando */ }
            finally { p.Dispose(); }
        }
        return list;
    }

    public void Encerrar(int pid)
    {
        using var p = Process.GetProcessById(pid);
        p.Kill(true);
    }
}

/// <summary>
/// Game Booster honesto: lista apenas apps de segundo plano CONHECIDOS e não essenciais e só encerra o que o
/// usuário selecionar. Não toca em processos do sistema, anti-cheat, drivers nem no próprio Tosco.
/// Encerrar processos NÃO é reversível por backup: o usuário reabre os apps manualmente.
/// </summary>
public sealed partial class GameBoosterService : IDisposable
{
    private readonly IProcessSource _source;

    /// <summary>Catálogo de apps (processo -> descrição, recomendado fechar antes de jogar).</summary>
    public static readonly IReadOnlyDictionary<string, (string Descricao, bool Recomendado)> Conhecidos =
        new Dictionary<string, (string, bool)>(StringComparer.OrdinalIgnoreCase)
        {
            ["OneDrive"] = (Loc.K("Sincronização do OneDrive (I/O de disco e rede em segundo plano)"), true),
            ["Teams"] = (Loc.K("Microsoft Teams (clássico)"), true),
            ["ms-teams"] = (Loc.K("Microsoft Teams (novo)"), true),
            ["Skype"] = ("Skype", true),
            ["Spotify"] = (Loc.K("Spotify (use só se não quiser música durante o jogo)"), false),
            ["Discord"] = (Loc.K("Discord (útil para voz; fechar remove overlay e chat)"), false),
            ["Steam"] = (Loc.K("Cliente Steam (alguns jogos exigem que fique aberto)"), false),
            ["EpicGamesLauncher"] = ("Epic Games Launcher", false),
            ["Battle.net"] = ("Battle.net launcher", false),
            ["Origin"] = ("EA Origin", false),
            ["EADesktop"] = ("EA app", false),
            ["GalaxyClient"] = ("GOG Galaxy", false),
            ["chrome"] = (Loc.K("Google Chrome (abas e extensões consomem RAM/CPU)"), true),
            ["msedge"] = ("Microsoft Edge", true),
            ["firefox"] = ("Mozilla Firefox", true),
            ["Dropbox"] = (Loc.K("Dropbox (sincronização)"), true),
            ["GoogleDriveFS"] = (Loc.K("Google Drive (sincronização)"), true),
            ["AdobeUpdateService"] = (Loc.K("Atualizador Adobe"), true),
            ["Widgets"] = (Loc.K("Widgets do Windows 11"), true),
            ["YourPhone"] = (Loc.K("Link com o Celular"), true),
            ["PhoneExperienceHost"] = (Loc.K("Link com o Celular"), true),
            ["WhatsApp"] = ("WhatsApp Desktop", true),
            ["Telegram"] = ("Telegram Desktop", false)
        };

    /// <summary>Processos que jamais são encerrados, mesmo se alguém tentar via IPC.</summary>
    public static readonly HashSet<string> Protegidos = new(StringComparer.OrdinalIgnoreCase)
    {
        "System", "Idle", "smss", "csrss", "wininit", "winlogon", "services", "lsass", "svchost", "explorer", "dwm",
        "fontdrvhost", "Registry", "MsMpEng", "Tosco", "ToscoOptmZDebloatW11", "vgc", "vgtray", "EasyAntiCheat", "EasyAntiCheat_EOS",
        "FACEIT", "faceitclient", "BEService", "BattlEye", "nvcontainer", "NVDisplay.Container", "audiodg"
    };

    public GameBoosterService(IProcessSource? source = null, IProcessControl? control = null, ITopologyProvider? topologia = null,
                              Diagnostics.IMemoryTools? memoria = null, string? jogosPath = null, ITimerResolution? timer = null)
    {
        _timerRes = timer ?? new SystemTimerResolution();
        _source = source ?? new SystemProcessSource();
        _control = control ?? new SystemProcessControl();
        _topoProvider = topologia ?? new SystemTopologyProvider();
        _memoria = memoria ?? new Diagnostics.SystemMemoryTools();
        _jogosPath = jogosPath;
        _jogos = CarregarJogos();
    }

    public List<BoosterCandidate> Planejar()
    {
        return _source.Listar()
            .Where(p => Conhecidos.ContainsKey(p.Nome) && !Protegidos.Contains(p.Nome))
            .GroupBy(p => p.Nome, StringComparer.OrdinalIgnoreCase)
            .Select(g =>
            {
                var info = Conhecidos[g.Key];
                return new BoosterCandidate(g.Key, Loc.T(info.Descricao), g.Count(), Math.Round(g.Sum(x => x.RamBytes) / 1048576.0, 0), info.Recomendado);
            })
            .OrderByDescending(c => c.RamMb)
            .ToList();
    }

    public BoosterResult Executar(IEnumerable<string> processosSelecionados)
    {
        var falhas = new List<string>();
        var ignorados = new List<string>();
        int encerrados = 0;
        long ram = 0;
        var selecionados = new HashSet<string>(processosSelecionados, StringComparer.OrdinalIgnoreCase);

        foreach (var nome in selecionados)
            if (Protegidos.Contains(nome) || !Conhecidos.ContainsKey(nome)) ignorados.Add(nome);

        foreach (var p in _source.Listar())
        {
            if (!selecionados.Contains(p.Nome) || Protegidos.Contains(p.Nome) || !Conhecidos.ContainsKey(p.Nome)) continue;
            try
            {
                _source.Encerrar(p.Pid);
                encerrados++;
                ram += p.RamBytes;
            }
            catch (Exception ex) { falhas.Add($"{p.Nome} (PID {p.Pid}): {ex.Message}"); }
        }
        return new BoosterResult(encerrados, ram / 1048576, falhas, ignorados);
    }
}
