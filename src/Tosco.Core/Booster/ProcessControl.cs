using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Tosco.Core.Booster;

/// <summary>Prioridade e afinidade (máscara de CPUs do grupo 0) de um processo.</summary>
public sealed record EstadoProcesso(ProcessPriorityClass Prioridade, ulong Afinidade);

/// <summary>Controle de prioridade/afinidade (abstração para testes).</summary>
public interface IProcessControl
{
    EstadoProcesso? Ler(int pid);
    /// <summary>Aplica prioridade e/ou afinidade. Lança exceção se o Windows (ou um anti-cheat) negar o acesso.</summary>
    void Definir(int pid, ProcessPriorityClass? prioridade, ulong? afinidade);
}

public sealed class SystemProcessControl : IProcessControl
{
    public EstadoProcesso? Ler(int pid)
    {
        try
        {
            using var p = Process.GetProcessById(pid);
            return new EstadoProcesso(p.PriorityClass, unchecked((ulong)(long)p.ProcessorAffinity));
        }
        catch { return null; }
    }

    public void Definir(int pid, ProcessPriorityClass? prioridade, ulong? afinidade)
    {
        using var p = Process.GetProcessById(pid);
        if (afinidade is { } a && a != 0) p.ProcessorAffinity = unchecked((IntPtr)(long)a);
        if (prioridade is { } pr) p.PriorityClass = pr;
    }
}

/// <summary>Divisão de CPUs: preferidas (jogo) e secundárias (apps de fundo).</summary>
public sealed record Topologia(ulong MascaraPreferida, ulong MascaraSecundaria, string Descricao);

public interface ITopologyProvider
{
    Topologia? Detectar();
}

public sealed record CpuSetInfo(int IndiceLogico, int Nucleo, int CacheL3, int ClasseEficiencia);

public static class TopologyAnalyzer
{
    /// <summary>
    /// CPU híbrida Intel (várias classes de eficiência): P-Cores = maior classe. AMD com mais de um L3 (CCDs): CCD0 = menor índice de L3.
    /// CPUs homogêneas com um único L3 retornam null (não há como separar sem prejudicar o jogo).
    /// </summary>
    public static Topologia? Analisar(IReadOnlyList<CpuSetInfo> cpus)
    {
        var validas = cpus.Where(c => c.IndiceLogico is >= 0 and < 64).ToList();
        if (validas.Count < 2) return null;

        ulong Mask(IEnumerable<CpuSetInfo> l) => l.Aggregate(0UL, (m, c) => m | (1UL << c.IndiceLogico));

        var classes = validas.Select(c => c.ClasseEficiencia).Distinct().OrderBy(x => x).ToList();
        if (classes.Count > 1)
        {
            var p = validas.Where(c => c.ClasseEficiencia == classes[^1]).ToList();
            var e = validas.Where(c => c.ClasseEficiencia != classes[^1]).ToList();
            return new Topologia(Mask(p), Mask(e), Loc.T("CPU híbrida: {0} threads em P-Cores para o jogo, {1} em E-Cores para apps de fundo", p.Count, e.Count));
        }

        var l3 = validas.Select(c => c.CacheL3).Distinct().OrderBy(x => x).ToList();
        if (l3.Count > 1)
        {
            var ccd0 = validas.Where(c => c.CacheL3 == l3[0]).ToList();
            var resto = validas.Where(c => c.CacheL3 != l3[0]).ToList();
            return new Topologia(Mask(ccd0), Mask(resto), Loc.T("CPU multi-CCD: {0} threads no CCD0 para o jogo, {1} no(s) demais CCD(s) para apps de fundo", ccd0.Count, resto.Count));
        }
        return null;
    }
}

/// <summary>Detecção real via GetSystemCpuSetInformation (Windows 10+).</summary>
public sealed class SystemTopologyProvider : ITopologyProvider
{
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetSystemCpuSetInformation(IntPtr info, uint tamanho, out uint retornado, IntPtr processo, uint flags);

    public Topologia? Detectar()
    {
        try
        {
            GetSystemCpuSetInformation(IntPtr.Zero, 0, out var need, IntPtr.Zero, 0);
            if (need == 0) return null;
            var buf = Marshal.AllocHGlobal((int)need);
            try
            {
                if (!GetSystemCpuSetInformation(buf, need, out var got, IntPtr.Zero, 0)) return null;
                var bytes = new byte[got];
                Marshal.Copy(buf, bytes, 0, (int)got);
                var lista = new List<CpuSetInfo>();
                int off = 0;
                while (off + 24 <= bytes.Length)
                {
                    int size = BitConverter.ToInt32(bytes, off);
                    if (size <= 0) break;
                    int tipo = BitConverter.ToInt32(bytes, off + 4);
                    if (tipo == 0) // CpuSetInformation
                    {
                        int grupo = BitConverter.ToUInt16(bytes, off + 12);
                        if (grupo == 0)
                            lista.Add(new CpuSetInfo(bytes[off + 14], bytes[off + 15], bytes[off + 16], bytes[off + 18]));
                    }
                    off += size;
                }
                return TopologyAnalyzer.Analisar(lista);
            }
            finally { Marshal.FreeHGlobal(buf); }
        }
        catch { return null; }
    }
}
