using System.Diagnostics;
using System.Globalization;
using System.Management;
using System.Runtime.InteropServices;
using System.ServiceProcess;
using Tosco.Core.Engine;

namespace Tosco.Core.Diagnostics;

/// <summary>
/// Coleta real, 100% somente-leitura: Registro, powercfg /getactivescheme, WMI (consulta), lista de processos e serviços, GlobalMemoryStatusEx e
/// NtQueryTimerResolution. Cada seção é isolada: se falhar, o fato fica null e o diagnóstico informa que não conseguiu medir.
/// </summary>
public sealed class WindowsSystemProbe : ISystemProbe
{
    /// <summary>Serviços opcionais conhecidos (nome interno). Estar rodando não significa estar "pesado": o diagnóstico só os lista.</summary>
    public static readonly string[] ServicosConhecidos = { "WSearch", "SysMain", "Spooler", "DiagTrack", "WerSvc", "MapsBroker" };

    private static readonly HashSet<string> IgnorarProcessos = new(StringComparer.OrdinalIgnoreCase)
    {
        "Idle", "System", "Registry", "Memory Compression", "Secure System", "Tosco", "ToscoOptmZDebloatW11", "msedgewebview2"
    };

    private readonly RegistryAccessor _reg;
    private readonly ICommandRunner _runner;
    private readonly bool _notebook;

    public WindowsSystemProbe(RegistryAccessor reg, ICommandRunner runner, bool notebook = false)
    {
        _reg = reg;
        _runner = runner;
        _notebook = notebook;
    }

    public SystemFacts Coletar()
    {
        var f = new SystemFacts { AgoraUtc = DateTime.UtcNow, Notebook = _notebook };

        Try(() => { var r = _runner.Run("powercfg", "/getactivescheme"); if (r.Ok) f.PlanoEnergia = r.StdOut.Trim(); });
        Try(() => { var v = _reg.Read("HKCU", @"Software\Microsoft\GameBar", "AutoGameModeEnabled"); f.GameModeLigado = v is null || v.Data != "0"; });
        Try(() =>
        {
            var gcs = _reg.Read("HKCU", @"System\GameConfigStore", "GameDVR_Enabled");
            var ace = _reg.Read("HKCU", @"Software\Microsoft\Windows\CurrentVersion\GameDVR", "AppCaptureEnabled");
            f.GameDvrLigado = gcs?.Data == "1" || ace?.Data == "1";
        });
        Try(() =>
        {
            var v = _reg.Read("HKLM", @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "DisableOverlays");
            var v2 = _reg.Read("HKLM", @"SOFTWARE\Microsoft\Windows\Dwm", "OverlayTestMode");
            f.MpoDesativado = v?.Data == "1" || v2?.Data == "5";
        });
        Try(() =>
        {
            var v = _reg.Read("HKLM", @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode");
            f.HagsLido = true;
            f.HagsModo = v is not null && int.TryParse(v.Data, NumberStyles.Integer, CultureInfo.InvariantCulture, out var m) ? m : null;
        });
        Try(() => { var v = _reg.Read("HKCU", @"Control Panel\Mouse", "MouseSpeed"); if (v is not null) f.AceleracaoMouse = v.Data.Trim() != "0"; });
        Try(() =>
        {
            if (NtQueryTimerResolution(out var min, out var max, out var atual) == 0)
                f.Timer = new TimerFato(atual / 10000.0, max / 10000.0, min / 10000.0);
        });
        Try(() => f.UptimeDias = Environment.TickCount64 / 86_400_000.0);
        Try(() =>
        {
            var m = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
            if (!GlobalMemoryStatusEx(ref m)) return;
            const double Mb = 1048576.0;
            f.Memoria = new MemoriaFato(m.ullTotalPhys / Mb, m.ullAvailPhys / Mb, (m.ullTotalPageFile - m.ullAvailPageFile) / Mb, m.ullTotalPageFile / Mb);
        });
        Try(() => ColetarProcessos(f));
        Try(() => f.ItensInicializacao = ItensDeInicializacao());
        Try(() =>
        {
            var ativos = new List<string>();
            foreach (var s in ServiceController.GetServices())
            {
                using (s)
                    if (s.Status == ServiceControllerStatus.Running && ServicosConhecidos.Contains(s.ServiceName, StringComparer.OrdinalIgnoreCase))
                        ativos.Add(s.ServiceName);
            }
            f.ServicosOpcionaisAtivos = ativos;
        });
        Try(() => f.Gpus = LerGpus());
        Try(() =>
        {
            var d = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory)!);
            f.DiscoSistema = new DiscoFato(d.AvailableFreeSpace / 1073741824.0, d.TotalSize / 1073741824.0);
        });
        Try(() =>
        {
            foreach (var o in Query(@"root\cimv2", "SELECT CurrentClockSpeed, MaxClockSpeed FROM Win32_Processor"))
            {
                f.ClockAtualMhz = Math.Max(f.ClockAtualMhz ?? 0, Convert.ToDouble(o["CurrentClockSpeed"] ?? 0));
                f.ClockMaxMhz = Math.Max(f.ClockMaxMhz ?? 0, Convert.ToDouble(o["MaxClockSpeed"] ?? 0));
            }
            if (f.ClockMaxMhz is 0) { f.ClockAtualMhz = null; f.ClockMaxMhz = null; }
        });
        Try(() =>
        {
            // Sem driver extra: só existe em alguns PCs e costuma exigir administrador. Falhou = fica null (não medido).
            double? max = null;
            foreach (var o in Query(@"root\wmi", "SELECT CurrentTemperature FROM MSAcpi_ThermalZoneTemperature"))
            {
                double c = Convert.ToDouble(o["CurrentTemperature"] ?? 0) / 10.0 - 273.15;
                if (c is > 0 and < 120) max = Math.Max(max ?? c, c);
            }
            f.TemperaturaC = max;
        });
        Try(() => f.VbsConfigurado = _reg.Read("HKLM", @"SYSTEM\CurrentControlSet\Control\DeviceGuard", "EnableVirtualizationBasedSecurity")?.Data == "1");
        Try(() => f.HvciConfigurado = _reg.Read("HKLM", @"SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity", "Enabled")?.Data == "1");
        return f;
    }

    private static void ColetarProcessos(SystemFacts f)
    {
        var todos = Process.GetProcesses();
        f.ProcessosTotal = todos.Length;
        var grupos = new Dictionary<string, (double mb, int n)>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in todos)
        {
            using (p)
            {
                try
                {
                    var nome = p.ProcessName;
                    if (IgnorarProcessos.Contains(nome)) continue;
                    var mb = p.WorkingSet64 / 1048576.0;
                    grupos[nome] = grupos.TryGetValue(nome, out var g) ? (g.mb + mb, g.n + 1) : (mb, 1);
                }
                catch { /* processo protegido ou encerrado: ignora */ }
            }
        }
        f.TopProcessos = grupos.OrderByDescending(g => g.Value.mb).Take(8).Select(g => new ProcessoFato(g.Key, Math.Round(g.Value.mb), g.Value.n)).ToList();
    }

    private List<string> ItensDeInicializacao()
    {
        var nomes = new List<string>();
        void Run(string hive, string path, string aprovados)
        {
            foreach (var nome in _reg.ValueNames(hive, path))
            {
                if (nome.Length == 0) continue;
                if (Desativado(_reg.Read(hive, aprovados, nome))) continue;
                nomes.Add(nome);
            }
        }
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string Aprov = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
        Run("HKCU", RunKey, Aprov);
        Run("HKLM", RunKey, Aprov);
        Run("HKLM", @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run", Aprov);

        foreach (var (pasta, hive) in new[] { (Environment.GetFolderPath(Environment.SpecialFolder.Startup), "HKCU"), (Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup), "HKLM") })
        {
            try
            {
                if (!Directory.Exists(pasta)) continue;
                foreach (var arq in Directory.EnumerateFiles(pasta))
                {
                    var n = Path.GetFileName(arq);
                    if (n.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                    if (Desativado(_reg.Read(hive, @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\StartupFolder", n))) continue;
                    nomes.Add(Path.GetFileNameWithoutExtension(n));
                }
            }
            catch { /* pasta inacessível */ }
        }
        return nomes.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>StartupApproved: primeiro byte par (02/06) = habilitado; ímpar (03/07) = desativado pelo usuário.</summary>
    internal static bool Desativado(ActionValue? v)
    {
        if (v is null || v.Kind != "binary" || v.Data.Length < 2) return false;
        return byte.TryParse(v.Data.AsSpan(0, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var b) && (b & 1) == 1;
    }

    private static List<GpuFato> LerGpus()
    {
        var lista = new List<GpuFato>();
        foreach (var o in Query(@"root\cimv2", "SELECT Name, DriverVersion, DriverDate FROM Win32_VideoController"))
        {
            var nome = (o["Name"]?.ToString() ?? "").Trim();
            if (nome.Length == 0) continue;
            if (new[] { "virtual", "remote", "mirage", "hyper-v", "parsec", "displaylink" }.Any(x => nome.Contains(x, StringComparison.OrdinalIgnoreCase))) continue;
            DateTime? data = null;
            try { if (o["DriverDate"]?.ToString() is { Length: > 0 } s) data = ManagementDateTimeConverter.ToDateTime(s).ToUniversalTime(); } catch { /* data ilegível */ }
            bool generico = nome.Contains("Basic Display", StringComparison.OrdinalIgnoreCase) || nome.Contains("Basic Render", StringComparison.OrdinalIgnoreCase);
            lista.Add(new GpuFato(nome, (o["DriverVersion"]?.ToString() ?? "").Trim(), data, generico));
        }
        return lista;
    }

    private static IEnumerable<ManagementBaseObject> Query(string scope, string wql)
    {
        using var s = new ManagementObjectSearcher(scope, wql);
        foreach (var o in s.Get()) yield return o;
    }

    private static void Try(Action a)
    {
        try { a(); } catch { /* seção indisponível: o fato fica null */ }
    }

    [DllImport("ntdll.dll")]
    private static extern int NtQueryTimerResolution(out uint minimo, out uint maximo, out uint atual);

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
