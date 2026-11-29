using System.Globalization;
using System.Management;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using Tosco.Core.Engine;

namespace Tosco.Core.Bios;

/// <summary>Leitura real: WMI (consultas SELECT), registro (somente leitura), GetFirmwareType e nvidia-smi -q. Nada é gravado.</summary>
public sealed class WmiBiosSource : IBiosSource
{
    private readonly ICommandRunner _runner;
    public WmiBiosSource(ICommandRunner? runner = null) => _runner = runner ?? new ProcessCommandRunner(8000);

    [DllImport("kernel32.dll")] private static extern bool GetFirmwareType(out int type);

    private static List<ManagementBaseObject> Q(string scope, string wql)
    {
        var l = new List<ManagementBaseObject>();
        using var s = new ManagementObjectSearcher(scope, wql);
        foreach (var o in s.Get()) l.Add(o);
        return l;
    }

    public BiosInfo? LerBios()
    {
        var o = Q(@"root\cimv2", "SELECT Manufacturer, SMBIOSBIOSVersion, ReleaseDate FROM Win32_BIOS").FirstOrDefault();
        if (o is null) return null;
        return new BiosInfo((o["Manufacturer"]?.ToString() ?? "").Trim(), (o["SMBIOSBIOSVersion"]?.ToString() ?? "").Trim(), ParseCimData(o["ReleaseDate"]?.ToString()));
    }

    public static DateTime? ParseCimData(string? s)
    {
        if (s is null || s.Length < 8) return null;
        return DateTime.TryParseExact(s[..8], "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
    }

    public PlacaInfo? LerPlaca()
    {
        var o = Q(@"root\cimv2", "SELECT Manufacturer, Product FROM Win32_BaseBoard").FirstOrDefault();
        return o is null ? null : new PlacaInfo((o["Manufacturer"]?.ToString() ?? "").Trim(), (o["Product"]?.ToString() ?? "").Trim());
    }

    public IReadOnlyList<ModuloMemoria> LerMemoria() =>
        Q(@"root\cimv2", "SELECT Speed, ConfiguredClockSpeed, SMBIOSMemoryType FROM Win32_PhysicalMemory")
            .Select(o => new ModuloMemoria(Convert.ToInt32(o["Speed"] ?? 0), Convert.ToInt32(o["ConfiguredClockSpeed"] ?? 0), Convert.ToInt32(o["SMBIOSMemoryType"] ?? 0))).ToList();

    public string? LerModoBoot()
    {
        try { if (GetFirmwareType(out var t)) return t == 2 ? "uefi" : t == 1 ? "legacy" : null; } catch { }
        return null;
    }

    public bool? LerSecureBoot()
    {
        try
        {
            using var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\SecureBoot\State");
            return k?.GetValue("UEFISecureBootEnabled") is int v ? v == 1 : null;
        }
        catch { return null; }
    }

    public TpmInfo? LerTpm()
    {
        var o = Q(@"root\cimv2\Security\MicrosoftTpm", "SELECT IsEnabled_InitialValue, SpecVersion FROM Win32_Tpm").FirstOrDefault();
        if (o is null) return new TpmInfo(false, null, "");
        var spec = (o["SpecVersion"]?.ToString() ?? "").Split(',')[0].Trim();
        return new TpmInfo(true, o["IsEnabled_InitialValue"] is bool b ? b : null, spec);
    }

    public bool? LerVirtualizacaoFirmware()
    {
        var o = Q(@"root\cimv2", "SELECT VirtualizationFirmwareEnabled FROM Win32_Processor").FirstOrDefault();
        return o?["VirtualizationFirmwareEnabled"] is bool b ? b : null;
    }

    public bool? LerHypervisorPresente()
    {
        var o = Q(@"root\cimv2", "SELECT HypervisorPresent FROM Win32_ComputerSystem").FirstOrDefault();
        return o?["HypervisorPresent"] is bool b ? b : null;
    }

    public string? LerCpu() => Q(@"root\cimv2", "SELECT Name FROM Win32_Processor").FirstOrDefault()?["Name"]?.ToString();

    public IReadOnlyList<GpuInfoBios> LerGpus()
    {
        var nomes = Q(@"root\cimv2", "SELECT Name FROM Win32_VideoController").Select(o => o["Name"]?.ToString() ?? "")
            .Where(n => n.Length > 0 && !n.Contains("Basic", StringComparison.OrdinalIgnoreCase)).ToList();
        var lista = new List<GpuInfoBios>();
        var nv = nomes.Any(n => n.Contains("nvidia", StringComparison.OrdinalIgnoreCase)) ? LerNvidiaSmi(_runner) : null;
        foreach (var n in nomes)
            lista.Add(n.Contains("nvidia", StringComparison.OrdinalIgnoreCase) && nv is not null ? new GpuInfoBios(n, nv.Value.vram, nv.Value.bar1) : new GpuInfoBios(n, null, null));
        return lista;
    }

    /// <summary>Extrai FB total e BAR1 total (MiB) da saída de "nvidia-smi -q -d MEMORY" (primeira GPU).</summary>
    public static (int vram, int bar1)? ParseNvidiaSmi(string saida)
    {
        var m = Regex.Match(saida ?? "", @"FB Memory Usage\s*\r?\n\s*Total\s*:\s*(\d+)\s*MiB[\s\S]*?BAR1 Memory Usage\s*\r?\n\s*Total\s*:\s*(\d+)\s*MiB", RegexOptions.IgnoreCase);
        return m.Success ? (int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value)) : null;
    }

    private static (int vram, int bar1)? LerNvidiaSmi(ICommandRunner runner)
    {
        try
        {
            var r = runner.Run("nvidia-smi", "-q -d MEMORY");
            return r.Ok ? ParseNvidiaSmi(r.StdOut) : null;
        }
        catch { return null; }
    }
}
