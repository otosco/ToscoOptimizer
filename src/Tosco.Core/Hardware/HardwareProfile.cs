using System.Text.Json.Serialization;

namespace Tosco.Core.Hardware;

/// <summary>Perfil de hardware/SO detectado. Tags alimentam o filtro "hardware" dos tweaks.</summary>
public sealed class HardwareProfile
{
    [JsonPropertyName("cpu_nome")] public string CpuNome { get; set; } = "";
    [JsonPropertyName("cpu_fabricante")] public string CpuFabricante { get; set; } = "";
    [JsonPropertyName("cpu_nucleos")] public int CpuNucleos { get; set; }
    [JsonPropertyName("gpus")] public List<string> Gpus { get; set; } = new();
    /// <summary>Nome da primeira GPU NVIDIA detectada ("" se não houver).</summary>
    [JsonPropertyName("nvidia_gpu")] public string NvidiaGpu { get; set; } = "";
    /// <summary>Versão do driver NVIDIA no formato do Painel de Controle (ex.: 551.23); "" se desconhecida.</summary>
    [JsonPropertyName("nvidia_driver")] public string NvidiaDriver { get; set; } = "";
    [JsonPropertyName("redes")] public List<string> Redes { get; set; } = new();
    [JsonPropertyName("ram_gb")] public double RamGb { get; set; }
    /// <summary>Clock informado pelo SPD/módulo (MHz). 0 se desconhecido.</summary>
    [JsonPropertyName("ram_mhz_nominal")] public int RamMhzNominal { get; set; }
    /// <summary>Clock realmente configurado pela BIOS, com XMP/EXPO ligado ou não (MHz). 0 se desconhecido.</summary>
    [JsonPropertyName("ram_mhz_configurado")] public int RamMhzConfigurado { get; set; }
    /// <summary>DDR3 | DDR4 | DDR5 | desconhecido</summary>
    [JsonPropertyName("ram_tipo")] public string RamTipo { get; set; } = "desconhecido";
    [JsonPropertyName("ram_modulos")] public int RamModulos { get; set; }
    [JsonPropertyName("discos")] public List<DiscoInfo> Discos { get; set; } = new();
    [JsonPropertyName("windows_build")] public int WindowsBuild { get; set; }
    [JsonPropertyName("windows_nome")] public string WindowsNome { get; set; } = "";
    [JsonPropertyName("notebook")] public bool Notebook { get; set; }

    [JsonPropertyName("tags")] public List<string> Tags => BuildTags();

    public List<string> BuildTags()
    {
        var tags = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "all" };
        var cpu = (CpuFabricante + " " + CpuNome).ToLowerInvariant();
        if (cpu.Contains("intel")) tags.Add("cpu_intel");
        if (cpu.Contains("amd") || cpu.Contains("ryzen") || cpu.Contains("authenticamd")) tags.Add("cpu_amd");

        foreach (var g in Gpus.Select(x => x.ToLowerInvariant()))
        {
            if (g.Contains("nvidia") || g.Contains("geforce") || g.Contains("rtx") || g.Contains("gtx")) tags.Add("gpu_nvidia");
            else if (g.Contains("radeon") || g.Contains("amd") || g.Contains("advanced micro")) tags.Add("gpu_amd");
            else if (g.Contains("intel")) tags.Add("gpu_intel");
        }
        foreach (var n in Redes.Select(x => x.ToLowerInvariant()))
        {
            if (n.Contains("intel")) tags.Add("nic_intel");
            if (n.Contains("realtek")) tags.Add("nic_realtek");
            if (n.Contains("killer")) tags.Add("nic_killer");
            if (n.Contains("wi-fi") || n.Contains("wireless") || n.Contains("wifi") || n.Contains("802.11")) tags.Add("nic_wifi");
            else tags.Add("nic_ethernet");
        }
        if (Discos.Any(d => d.Tipo == "nvme")) tags.Add("nvme");
        if (Discos.Any(d => d.Tipo == "ssd")) tags.Add("ssd");
        if (Discos.Any(d => d.Tipo == "hdd")) tags.Add("hdd");
        if (Discos.Count > 0 && Discos.All(d => d.Tipo is "nvme" or "ssd")) tags.Add("sem_hdd");

        tags.Add(Notebook ? "notebook" : "desktop");
        if (WindowsBuild >= 22000) tags.Add("win11"); else if (WindowsBuild > 0) tags.Add("win10");
        if (RamGb > 0 && RamGb <= 8.5) tags.Add("ram_ate_8gb");
        if (RamGb > 0 && RamGb <= 16.5) tags.Add("ram_ate_16gb");
        if (RamGb > 16.5) tags.Add("ram_acima_16gb");
        return tags.OrderBy(t => t, StringComparer.Ordinal).ToList();
    }
}

public sealed class DiscoInfo
{
    [JsonPropertyName("modelo")] public string Modelo { get; set; } = "";
    /// <summary>nvme | ssd | hdd | desconhecido</summary>
    [JsonPropertyName("tipo")] public string Tipo { get; set; } = "desconhecido";
    [JsonPropertyName("tamanho_gb")] public double TamanhoGb { get; set; }
}
