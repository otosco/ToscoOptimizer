namespace Tosco.Core.Diagnostics;

public sealed record ProcessoFato(string Nome, double MemMb, int Instancias);

public sealed record GpuFato(string Nome, string Versao, DateTime? DataDriver, bool Generico);

public sealed record DiscoFato(double LivreGb, double TotalGb);

public sealed record MemoriaFato(double TotalMb, double LivreMb, double CompromissadaMb, double LimiteCommitMb);

public sealed record TimerFato(double AtualMs, double MelhorMs, double PadraoMs);

/// <summary>
/// Fotografia somente-leitura do estado do sistema relevante a desempenho. Campos null = não foi possível ler (nunca inventamos valor).
/// É a única entrada do analisador de diagnóstico, o que permite testar as regras sem hardware.
/// </summary>
public sealed class SystemFacts
{
    public DateTime AgoraUtc { get; set; } = DateTime.UtcNow;
    /// <summary>Saída de "powercfg /getactivescheme" (GUID + nome do plano).</summary>
    public string? PlanoEnergia { get; set; }
    public bool? GameModeLigado { get; set; }
    public bool? GameDvrLigado { get; set; }
    public bool? MpoDesativado { get; set; }
    /// <summary>null = padrão do driver; 1 = desligado; 2 = ligado.</summary>
    public int? HagsModo { get; set; }
    public bool HagsLido { get; set; }
    public bool? AceleracaoMouse { get; set; }
    public TimerFato? Timer { get; set; }
    public double? UptimeDias { get; set; }
    public MemoriaFato? Memoria { get; set; }
    public int? ProcessosTotal { get; set; }
    public List<ProcessoFato> TopProcessos { get; set; } = new();
    public List<string>? ItensInicializacao { get; set; }
    /// <summary>Nomes (nome interno) dos serviços opcionais conhecidos que estão rodando. null = não leu.</summary>
    public List<string>? ServicosOpcionaisAtivos { get; set; }
    public List<GpuFato>? Gpus { get; set; }
    public DiscoFato? DiscoSistema { get; set; }
    public double? TemperaturaC { get; set; }
    public double? ClockAtualMhz { get; set; }
    public double? ClockMaxMhz { get; set; }
    public bool? VbsConfigurado { get; set; }
    public bool? HvciConfigurado { get; set; }
    public bool Notebook { get; set; }
}

/// <summary>Fonte dos fatos. A real lê Registro/WMI/processos; nos testes entra um fake.</summary>
public interface ISystemProbe
{
    SystemFacts Coletar();
}
