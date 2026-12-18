using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Tosco.Core.Measure;

public sealed record TimerLido(double AtualMs, double MelhorMs, double PadraoMs);

/// <summary>Tudo que o teste de latência precisa do sistema. Em produção usa o relógio e o Windows reais; nos testes, um relógio falso e determinístico.</summary>
public interface IBenchEnv
{
    /// <summary>Relógio monotônico de alta resolução (ms).</summary>
    double AgoraMs();
    void Dormir(int ms);
    /// <summary>Executa <paramref name="n"/> chamadas de sistema simples de escalonamento (SwitchToThread).</summary>
    void Syscalls(int n);
    /// <summary>Carga fixa e determinística de CPU.</summary>
    void CargaCpu();
    /// <summary>Uma passada de cópia de memória; devolve os bytes copiados.</summary>
    long CopiaMemoria();
    /// <summary>Leitura (somente leitura) da resolução do timer; null se indisponível.</summary>
    TimerLido? LerTimer();
}

public sealed record BenchOptions
{
    /// <summary>Orçamento de tempo do teste de Sleep(1).</summary>
    public double JitterMs { get; init; } = 5000;
    public int JitterMaxAmostras { get; init; } = 1500;
    public double SyscallMs { get; init; } = 1200;
    public int SyscallPorLote { get; init; } = 1000;
    public int CpuRepeticoes { get; init; } = 40;
    public int CpuAquecimento { get; init; } = 2;
    public int MemPassadas { get; init; } = 30;
    public int MemAquecimento { get; init; } = 2;
    public int Blocos { get; init; } = 5;
}

public sealed record ResultadoBench(List<MetricaValor> Metricas, TimerLido? Timer, double DuracaoSeg);

/// <summary>
/// Teste rápido de latência do SISTEMA (somente leitura: não altera nada, não pede resolução de timer). Mede o jitter do agendador
/// (Sleep(1)), o custo de uma chamada de sistema, a regularidade do tempo de CPU e, de brinde, a taxa de cópia de memória.
/// NÃO mede FPS nem frametime de jogo.
/// </summary>
public static class LatencyBench
{
    public static ResultadoBench Executar(IBenchEnv env, BenchOptions? opt = null, Action<string>? progresso = null)
    {
        opt ??= new BenchOptions();
        double inicio = env.AgoraMs();
        var m = new List<MetricaValor>();

        // ---- 1) jitter do agendador: Sleep(1) ----
        progresso?.Invoke("jitter");
        var duracoes = new List<double>();
        double fim = env.AgoraMs() + opt.JitterMs;
        while (duracoes.Count < opt.JitterMaxAmostras && env.AgoraMs() < fim)
        {
            double t0 = env.AgoraMs();
            env.Dormir(1);
            duracoes.Add(env.AgoraMs() - t0);
        }
        var excesso = duracoes.Select(d => Math.Max(0, d - 1.0)).ToList();
        Add(m, opt, Metricas.SleepMediana, duracoes, Estatisticas.Mediana);
        Add(m, opt, Metricas.JitterMedia, excesso, Estatisticas.Media);
        Add(m, opt, Metricas.JitterP95, excesso, v => Estatisticas.Percentil(v.OrderBy(x => x).ToArray(), 95));
        Add(m, opt, Metricas.JitterP99, excesso, v => Estatisticas.Percentil(v.OrderBy(x => x).ToArray(), 99));
        Add(m, opt, Metricas.JitterMax, excesso, v => v.Count == 0 ? 0 : v.Max());
        Add(m, opt, Metricas.JitterDesvio, duracoes, Estatisticas.Desvio);

        // ---- 2) chamadas de sistema em lote (ns por chamada) ----
        progresso?.Invoke("syscall");
        env.Syscalls(opt.SyscallPorLote); // aquecimento
        var lotes = new List<double>();
        double fimSys = env.AgoraMs() + opt.SyscallMs;
        while (lotes.Count < 600 && env.AgoraMs() < fimSys)
        {
            double t0 = env.AgoraMs();
            env.Syscalls(opt.SyscallPorLote);
            lotes.Add((env.AgoraMs() - t0) * 1_000_000.0 / opt.SyscallPorLote);
        }
        Add(m, opt, Metricas.SyscallMedio, lotes, Estatisticas.Media);
        Add(m, opt, Metricas.SyscallP99, lotes, v => Estatisticas.Percentil(v.OrderBy(x => x).ToArray(), 99));

        // ---- 3) carga fixa de CPU ----
        progresso?.Invoke("cpu");
        for (int i = 0; i < opt.CpuAquecimento; i++) env.CargaCpu();
        var cpu = new List<double>();
        for (int i = 0; i < opt.CpuRepeticoes; i++)
        {
            double t0 = env.AgoraMs();
            env.CargaCpu();
            cpu.Add(env.AgoraMs() - t0);
        }
        Add(m, opt, Metricas.CpuTempo, cpu, Estatisticas.Media);
        Add(m, opt, Metricas.CpuVariacao, cpu, v => { double md = Estatisticas.Media(v); return md == 0 ? 0 : Estatisticas.Desvio(v) / md * 100.0; });
        m.Add(new MetricaValor { Id = Metricas.CpuDeriva, Valor = Estatisticas.DerivaPercentual(cpu), Erro = null, N = cpu.Count });

        // ---- 4) cópia de memória (MB/s) ----
        progresso?.Invoke("mem");
        for (int i = 0; i < opt.MemAquecimento; i++) env.CopiaMemoria();
        var taxas = new List<double>();
        for (int i = 0; i < opt.MemPassadas; i++)
        {
            double t0 = env.AgoraMs();
            long bytes = env.CopiaMemoria();
            double dt = env.AgoraMs() - t0;
            if (dt > 0) taxas.Add(bytes / 1_000_000.0 / (dt / 1000.0));
        }
        Add(m, opt, Metricas.MemTaxa, taxas, Estatisticas.Media);
        // queda ao longo do teste: positiva = taxa caiu (inverso da deriva da taxa)
        m.Add(new MetricaValor { Id = Metricas.MemDeriva, Valor = -Estatisticas.DerivaPercentual(taxas), Erro = null, N = taxas.Count });

        return new ResultadoBench(m, env.LerTimer(), (env.AgoraMs() - inicio) / 1000.0);
    }

    private static void Add(List<MetricaValor> destino, BenchOptions opt, string id, IReadOnlyList<double> amostras, Func<IReadOnlyList<double>, double> metrica)
    {
        destino.Add(new MetricaValor
        {
            Id = id,
            Valor = amostras.Count == 0 ? 0 : metrica(amostras),
            Erro = Estatisticas.ErroPorBlocos(amostras, metrica, opt.Blocos),
            N = amostras.Count
        });
    }
}

/// <summary>Ambiente real: Stopwatch, Thread.Sleep, SwitchToThread, NtQueryTimerResolution (somente leitura).</summary>
public sealed class RealBenchEnv : IBenchEnv
{
    private static readonly double MsPorTick = 1000.0 / Stopwatch.Frequency;
    private byte[]? _origem, _destino;
    private static int _sumidouro;

    [DllImport("kernel32.dll")] private static extern int SwitchToThread();
    [DllImport("ntdll.dll")] private static extern int NtQueryTimerResolution(out uint minimo, out uint maximo, out uint atual);

    public double AgoraMs() => Stopwatch.GetTimestamp() * MsPorTick;

    public void Dormir(int ms) => Thread.Sleep(ms);

    public void Syscalls(int n)
    {
        int s = 0;
        for (int i = 0; i < n; i++) s += SwitchToThread();
        _sumidouro = s;
    }

    [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.AggressiveOptimization)]
    public void CargaCpu()
    {
        // xorshift de 32 bits: dependência de dados entre iterações impede que o JIT elimine o laço.
        uint x = 2463534242u;
        for (int i = 0; i < 25_000_000; i++)
        {
            x ^= x << 13; x ^= x >> 17; x ^= x << 5;
        }
        _sumidouro = (int)x;
    }

    public long CopiaMemoria()
    {
        const int Tam = 32 * 1024 * 1024;
        if (_origem is null)
        {
            _origem = new byte[Tam];
            _destino = new byte[Tam];
            new Random(12345).NextBytes(_origem);
        }
        Buffer.BlockCopy(_origem, 0, _destino!, 0, Tam);
        _sumidouro = _destino![Tam - 1];
        return Tam;
    }

    public TimerLido? LerTimer()
    {
        try
        {
            if (NtQueryTimerResolution(out var min, out var max, out var atual) != 0) return null;
            return new TimerLido(atual / 10000.0, max / 10000.0, min / 10000.0);
        }
        catch { return null; }
    }
}
