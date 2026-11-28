using System.Management;

namespace Tosco.Core.Hardware;

/// <summary>Detecta hardware via WMI. Cada consulta é isolada: falha em uma não derruba o app.</summary>
public static class HardwareDetector
{
    public static HardwareProfile Detect()
    {
        var p = new HardwareProfile();

        Try(() =>
        {
            foreach (var o in Query(@"root\cimv2", "SELECT Name, Manufacturer, NumberOfCores FROM Win32_Processor"))
            {
                p.CpuNome = (o["Name"]?.ToString() ?? "").Trim();
                p.CpuFabricante = (o["Manufacturer"]?.ToString() ?? "").Trim();
                p.CpuNucleos += Convert.ToInt32(o["NumberOfCores"] ?? 0);
            }
        });

        Try(() =>
        {
            foreach (var o in Query(@"root\cimv2", "SELECT Name FROM Win32_VideoController"))
                if (o["Name"]?.ToString() is { Length: > 0 } n && !n.Contains("Basic", StringComparison.OrdinalIgnoreCase)) p.Gpus.Add(n);
        });

        Try(() =>
        {
            foreach (var o in Query(@"root\cimv2", "SELECT Name FROM Win32_NetworkAdapter WHERE PhysicalAdapter = TRUE"))
                if (o["Name"]?.ToString() is { Length: > 0 } n) p.Redes.Add(n);
        });

        Try(() =>
        {
            foreach (var o in Query(@"root\cimv2", "SELECT TotalPhysicalMemory FROM Win32_ComputerSystem"))
                p.RamGb = Math.Round(Convert.ToDouble(o["TotalPhysicalMemory"] ?? 0) / (1024.0 * 1024 * 1024), 1);
        });

        Try(() =>
        {
            foreach (var o in Query(@"root\cimv2", "SELECT Speed, ConfiguredClockSpeed, SMBIOSMemoryType FROM Win32_PhysicalMemory"))
            {
                p.RamModulos++;
                p.RamMhzNominal = Math.Max(p.RamMhzNominal, Convert.ToInt32(o["Speed"] ?? 0));
                p.RamMhzConfigurado = Math.Max(p.RamMhzConfigurado, Convert.ToInt32(o["ConfiguredClockSpeed"] ?? 0));
                p.RamTipo = Convert.ToInt32(o["SMBIOSMemoryType"] ?? 0) switch { 24 => "DDR3", 26 => "DDR4", 34 => "DDR5", _ => p.RamTipo };
            }
        });

        Try(() =>
        {
            foreach (var o in Query(@"root\cimv2", "SELECT Caption, BuildNumber FROM Win32_OperatingSystem"))
            {
                p.WindowsNome = (o["Caption"]?.ToString() ?? "").Trim();
                int.TryParse(o["BuildNumber"]?.ToString(), out var b);
                p.WindowsBuild = b;
            }
        });

        Try(() =>
        {
            foreach (var o in Query(@"root\cimv2", "SELECT ChassisTypes FROM Win32_SystemEnclosure"))
                if (o["ChassisTypes"] is ushort[] ct && ct.Any(c => c is 8 or 9 or 10 or 11 or 12 or 14 or 18 or 21))
                    p.Notebook = true;
        });

        Try(() =>
        {
            // MSFT_PhysicalDisk: MediaType 3=HDD, 4=SSD ; BusType 17=NVMe
            foreach (var o in Query(@"root\Microsoft\Windows\Storage", "SELECT FriendlyName, MediaType, BusType, Size FROM MSFT_PhysicalDisk"))
            {
                var media = Convert.ToInt32(o["MediaType"] ?? 0);
                var bus = Convert.ToInt32(o["BusType"] ?? 0);
                p.Discos.Add(new DiscoInfo
                {
                    Modelo = o["FriendlyName"]?.ToString() ?? "",
                    Tipo = bus == 17 ? "nvme" : media == 4 ? "ssd" : media == 3 ? "hdd" : "desconhecido",
                    TamanhoGb = Math.Round(Convert.ToDouble(o["Size"] ?? 0) / (1024.0 * 1024 * 1024), 0)
                });
            }
        });

        return p;
    }

    private static IEnumerable<ManagementBaseObject> Query(string scope, string wql)
    {
        using var s = new ManagementObjectSearcher(scope, wql);
        foreach (var o in s.Get()) yield return o;
    }

    private static void Try(Action a)
    {
        try { a(); } catch { /* WMI indisponível/sem permissão: perfil parcial, filtros caem em "all" */ }
    }
}
