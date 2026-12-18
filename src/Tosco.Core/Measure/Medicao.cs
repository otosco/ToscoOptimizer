namespace Tosco.Core.Measure;

/// <summary>Um valor medido: valor central, erro-padrão (null se houve poucas amostras) e nº de amostras.</summary>
public sealed class MetricaValor
{
    public string Id { get; set; } = "";
    public double Valor { get; set; }
    public double? Erro { get; set; }
    public int N { get; set; }
}

/// <summary>
/// Uma execução do teste rápido de latência, salva localmente. Contém só números do teste e dados genéricos do ambiente
/// (build do Windows, núcleos lógicos): sem nome de usuário, de máquina, serial ou caminhos.
/// </summary>
public sealed class Medicao
{
    public string Id { get; set; } = "";
    /// <summary>"antes", "depois" ou texto livre curto.</summary>
    public string Rotulo { get; set; } = "";
    public DateTime DataUtc { get; set; }
    public string Versao { get; set; } = "";
    public int WindowsBuild { get; set; }
    public int NucleosLogicos { get; set; }
    /// <summary>Quantos ajustes do catálogo estavam ativos na hora da medição (null se não foi possível ler).</summary>
    public int? TweaksAtivos { get; set; }
    public double TimerAtualMs { get; set; }
    public double TimerMelhorMs { get; set; }
    public double DuracaoSeg { get; set; }
    public List<MetricaValor> Metricas { get; set; } = new();

    public MetricaValor? Metrica(string id) => Metricas.FirstOrDefault(m => m.Id == id);
}

/// <summary>Linha de métrica já com nome/unidade traduzidos, para a UI e para exibição.</summary>
public sealed record MetricaLinha(string Id, string Nome, string Descricao, string Unidade, double Valor, double? Erro, int N, bool MenorMelhor);

public sealed record MedicaoDetalhe(Medicao Medicao, List<MetricaLinha> Itens, List<string> Notas);

/// <summary>Metadados de cada métrica: nome/descrição (chaves pt-BR traduzíveis), unidade, direção do "melhor" e se entra no veredito da comparação.</summary>
public sealed record MetricaMeta(string Id, string NomePt, string Unidade, bool MenorMelhor, bool Comparavel, string DescricaoPt);

public static class Metricas
{
    public const string SleepMediana = "sleep1_mediana_ms";
    public const string JitterMedia = "jitter_media_ms";
    public const string JitterP95 = "jitter_p95_ms";
    public const string JitterP99 = "jitter_p99_ms";
    public const string JitterMax = "jitter_max_ms";
    public const string JitterDesvio = "jitter_desvio_ms";
    public const string SyscallMedio = "syscall_ns_medio";
    public const string SyscallP99 = "syscall_ns_p99";
    public const string CpuTempo = "cpu_tempo_medio_ms";
    public const string CpuVariacao = "cpu_variacao_pct";
    public const string CpuDeriva = "cpu_deriva_pct";
    public const string MemTaxa = "mem_mbs_medio";
    public const string MemDeriva = "mem_deriva_pct";

    public static readonly IReadOnlyList<MetricaMeta> Todas = new List<MetricaMeta>
    {
        new(SleepMediana, Loc.K("Duração real de Sleep(1) (mediana)"), "ms", true, true,
            Loc.K("Granularidade efetiva do timer vista por um programa comum: perto de 15,6 ms no padrão do Windows, perto de 1 ms ou menos com resolução alta.")),
        new(JitterMedia, Loc.K("Jitter do agendador: excesso médio sobre 1 ms"), "ms", true, true,
            Loc.K("Quanto, em média, Sleep(1) demora além de 1 ms. Menor = o agendador devolve a CPU ao programa mais perto do pedido.")),
        new(JitterP95, Loc.K("Jitter do agendador: p95"), "ms", true, true,
            Loc.K("95% das esperas ficaram abaixo desse excesso.")),
        new(JitterP99, Loc.K("Jitter do agendador: p99"), "ms", true, true,
            Loc.K("99% das esperas ficaram abaixo desse excesso; mostra os picos raros que viram engasgos.")),
        new(JitterMax, Loc.K("Jitter do agendador: máximo"), "ms", true, true,
            Loc.K("Pior espera isolada do teste. É a métrica mais ruidosa: um único evento do sistema a muda.")),
        new(JitterDesvio, Loc.K("Jitter do agendador: desvio-padrão"), "ms", true, true,
            Loc.K("Dispersão da duração de Sleep(1): quanto menor, mais regular o agendamento.")),
        new(SyscallMedio, Loc.K("Chamada de sistema (SwitchToThread): média"), "ns", true, true,
            Loc.K("Custo médio de uma chamada de sistema simples de escalonamento, medida em lotes.")),
        new(SyscallP99, Loc.K("Chamada de sistema (SwitchToThread): p99"), "ns", true, true,
            Loc.K("Lotes mais lentos do teste de chamadas de sistema (cauda da distribuição).")),
        new(CpuTempo, Loc.K("Carga fixa de CPU: tempo médio"), "ms", true, true,
            Loc.K("Tempo para uma conta inteira fixa. Reflete clock real da CPU e concorrência de outros processos.")),
        new(CpuVariacao, Loc.K("Carga fixa de CPU: variação (coeficiente de variação)"), "%", true, true,
            Loc.K("Desvio-padrão em % da média. Variação alta indica clock instável ou processos competindo pela CPU.")),
        new(CpuDeriva, Loc.K("Carga fixa de CPU: deriva (último terço vs primeiro)"), "%", true, false,
            Loc.K("Positivo = a CPU ficou mais lenta ao longo do teste (possível limite térmico/de energia). Informativo.")),
        new(MemTaxa, Loc.K("Cópia de memória: taxa média"), "MB/s", false, true,
            Loc.K("Taxa de cópia de um bloco grande de memória. Maior = melhor. Depende de RAM, XMP/EXPO e canais.")),
        new(MemDeriva, Loc.K("Cópia de memória: queda ao longo do teste"), "%", true, false,
            Loc.K("Positivo = a taxa caiu ao longo do teste. Informativo.")),
    };

    public static MetricaMeta? Meta(string id) => Todas.FirstOrDefault(m => m.Id == id);
}
