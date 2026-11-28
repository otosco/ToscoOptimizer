using System.Runtime.InteropServices;
using Tosco.Core.Engine;

namespace Tosco.Core.Diagnostics;

/// <summary>nivel: ok | atencao | info</summary>
public sealed record DiagnosticItem(string Id, string Titulo, string Valor, string Nivel, string Explicacao);

/// <summary>Diagnósticos somente-leitura do estado real do Windows (nada é alterado).</summary>
public sealed class DiagnosticsService
{
    private readonly RegistryAccessor _reg;
    private readonly ICommandRunner _runner;

    private readonly IMemoryTools _mem;
    private readonly CacheCleaner _cache;
    private readonly LatencyService _lat;

    public DiagnosticsService(RegistryAccessor reg, ICommandRunner runner, IMemoryTools? mem = null,
                              CacheCleaner? cache = null, LatencyService? lat = null)
    {
        _reg = reg;
        _runner = runner;
        _mem = mem ?? new SystemMemoryTools();
        _cache = cache ?? new CacheCleaner();
        _lat = lat ?? new LatencyService();
    }

    // ---------- Fase 3: leituras e limpezas rápidas ----------

    /// <summary>Resolução do timer em ms (mínimo/padrão, melhor possível e atual). Null se a chamada nativa falhar.</summary>
    public sealed record TimerInfo(double AtualMs, double MelhorMs, double PadraoMs);

    public TimerInfo? LerTimerResolution()
    {
        try
        {
            if (NtQueryTimerResolution(out var min, out var max, out var atual) != 0) return null;
            return new TimerInfo(atual / 10000.0, max / 10000.0, min / 10000.0);
        }
        catch { return null; }
    }

    public MemoriaInfo? LerMemoria() => _mem.Ler();

    /// <summary>Botão "Limpar Standby List": mede antes/depois e informa o que foi realmente liberado.</summary>
    public LimpezaStandbyResult LimparStandby()
    {
        var antes = _mem.Ler();
        var (ok, msg) = _mem.LimparStandby();
        var depois = ok ? _mem.Ler() : antes;
        return new LimpezaStandbyResult(ok, msg, antes?.StandbyMb ?? 0, depois?.StandbyMb ?? 0);
    }

    public List<CacheMedida> MedirCaches() => _cache.Medir();

    public LimpezaCacheResult LimparCaches(IEnumerable<string>? ids = null) => _cache.Limpar(ids);

    public List<LatenciaResultado> TestarRede(int amostras = 10) => _lat.Testar(amostras);

    [DllImport("ntdll.dll")]
    private static extern int NtQueryTimerResolution(out uint minimo, out uint maximo, out uint atual);

    public List<DiagnosticItem> Executar()
    {
        var itens = new List<DiagnosticItem>();
        void Add(Func<DiagnosticItem> f)
        {
            try { itens.Add(f()); }
            catch (Exception ex) { itens.Add(new("erro", Loc.T("Diagnóstico indisponível"), ex.Message, "info", Loc.T("A leitura falhou; isso não altera nada no sistema."))); }
        }

        Add(() =>
        {
            var plano = _runner.Run("powercfg", "/getactivescheme");
            var texto = plano.Ok ? plano.StdOut.Trim() : Loc.T("indisponível");
            var alto = texto.Contains("8c5e7fda", StringComparison.OrdinalIgnoreCase) || texto.Contains("e9a42b02", StringComparison.OrdinalIgnoreCase);
            return new("plano_energia", Loc.T("Plano de energia ativo"), texto, alto ? "ok" : "info",
                Loc.T("Planos de Alto/Máximo Desempenho evitam que a CPU reduza clock durante o jogo; em notebooks aumentam consumo e temperatura."));
        });

        Add(() =>
        {
            var v = _reg.Read("HKCU", @"Software\Microsoft\GameBar", "AutoGameModeEnabled");
            var ligado = v is null || v.Data != "0"; // padrão do Windows 10/11: ligado
            return new("game_mode", Loc.T("Modo de Jogo do Windows"), ligado ? Loc.T("Ativado") : Loc.T("Desativado"), ligado ? "ok" : "atencao",
                Loc.T("Mantenha ativado: reduz interferência de tarefas de segundo plano (Windows Update/Defender) durante jogos."));
        });

        Add(() =>
        {
            var v = _reg.Read("HKLM", @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode");
            var txt = v is null ? Loc.T("Padrão do driver") : v.Data == "2" ? Loc.T("Ativado") : v.Data == "1" ? Loc.T("Desativado") : v.Data;
            return new("hags", Loc.T("Agendamento de GPU acelerado por hardware (HAGS)"), txt, "info",
                Loc.T("Efeito varia por GPU/driver. Necessário para DLSS Frame Generation em GPUs NVIDIA RTX 40; pode ajudar ou piorar em outras. Teste no seu jogo."));
        });

        Add(() =>
        {
            var v = _reg.Read("HKLM", @"SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity", "Enabled");
            var ligado = v?.Data == "1";
            return new("hvci", Loc.T("Integridade de Memória (HVCI)"), ligado ? Loc.T("Ativada") : Loc.T("Desativada/não configurada"), "info",
                Loc.T("Aumenta a segurança do kernel e pode custar alguns % de FPS em CPUs antigas. Vanguard e FACEIT podem exigir HVCI ligada ou desligada conforme o jogo; o Tosco NÃO altera isso no Modo Seguro Anti-Cheat."));
        });

        Add(() =>
        {
            var v = _reg.Read("HKLM", @"SYSTEM\CurrentControlSet\Control\DeviceGuard", "EnableVirtualizationBasedSecurity");
            var ligado = v?.Data == "1";
            return new("vbs", Loc.T("Segurança Baseada em Virtualização (VBS)"), ligado ? Loc.T("Ativada") : Loc.T("Desativada/não configurada"), "info",
                Loc.T("Pré-requisito do HVCI. Em alguns hardwares reduz FPS de forma mensurável; a decisão é segurança versus desempenho."));
        });

        Add(() =>
        {
            var v = _reg.Read("HKLM", @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "DisableOverlays");
            var v2 = _reg.Read("HKLM", @"SOFTWARE\Microsoft\Windows\Dwm", "OverlayTestMode");
            var desligado = v?.Data == "1" || v2?.Data == "5";
            return new("mpo", Loc.T("Multi-Plane Overlay (MPO)"), desligado ? Loc.T("Desativado") : Loc.T("Padrão do Windows/driver"), "info",
                Loc.T("Só vale desativar se você sofre flicker, tela preta ao Alt+Tab ou engasgos em multi-monitor."));
        });

        Add(() =>
        {
            int rc = NtQueryTimerResolution(out var min, out var max, out var atual);
            if (rc != 0) return new("timer", Loc.T("Resolução do timer do Windows"), Loc.T("indisponível"), "info", Loc.T("NtQueryTimerResolution falhou."));
            string ms(uint u) => (u / 10000.0).ToString("0.000", System.Globalization.CultureInfo.InvariantCulture) + " ms";
            return new("timer", Loc.T("Resolução do timer do Windows"), Loc.T("atual {0} (melhor possível {1}, padrão {2})", ms(atual), ms(max), ms(min)), "info",
                Loc.T("Jogos costumam pedir 1 ms ou 0,5 ms sozinhos enquanto rodam. Valor atual alto em repouso é normal e não indica problema."));
        });

        Add(() =>
        {
            var mem = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
            if (!GlobalMemoryStatusEx(ref mem)) throw new InvalidOperationException("GlobalMemoryStatusEx falhou");
            var total = mem.ullTotalPhys / 1073741824.0;
            var livre = mem.ullAvailPhys / 1073741824.0;
            var nivel = livre < 2 ? "atencao" : "ok";
            return new("ram", Loc.T("Memória RAM"), Loc.T("{0:0.0} GB livres de {1:0.0} GB ({2}% em uso)", livre, total, mem.dwMemoryLoad), nivel,
                Loc.T("Com menos de ~2 GB livres durante o jogo o Windows passa a paginar em disco, causando quedas fortes de 1% Low."));
        });

        Add(() =>
        {
            var v = _reg.Read("HKLM", @"SYSTEM\CurrentControlSet\Control\PriorityControl", "Win32PrioritySeparation");
            return new("prio_sep", "Win32PrioritySeparation", v?.Data ?? Loc.T("padrão (2)"), "info",
                Loc.T("Controla quanto tempo de CPU o app em primeiro plano recebe. O padrão do Windows (2) é adequado para a maioria dos jogos."));
        });

        Add(() =>
        {
            var m = _mem.Ler() ?? throw new InvalidOperationException(Loc.T("Leitura da lista de memória indisponível"));
            var nivel = m.StandbyMb > m.TotalMb * 0.5 && m.LivreMb < 512 ? "atencao" : "info";
            return new("standby", Loc.T("RAM Ativa vs Standby"), Loc.T("Ativa {0:0} MB | Standby {1:0} MB ({2:0.#}%) | Livre {3:0} MB", m.AtivaMb, m.StandbyMb, m.StandbyPercentual, m.LivreMb), nivel,
                Loc.T("Standby é cache de arquivos reaproveitável: o Windows a libera sob demanda, então um valor alto sozinho NÃO é problema. Limpar só ajuda em casos de stutter por Standby gigante com pouca RAM livre; depois da limpeza o cache precisa ser reconstruído do disco."));
        });

        Add(() =>
        {
            var u = UptimeService.Atual();
            return new("uptime", Loc.T("Tempo ligado (uptime)"), Loc.T("{0:0.#} dias", u.Dias), u.Longo ? "atencao" : "ok", u.Mensagem);
        });

        return itens;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MEMORYSTATUSEX
    {
        public uint dwLength;
        public uint dwMemoryLoad;
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);
}
