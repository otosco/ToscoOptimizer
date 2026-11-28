using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace Tosco.Core.Diagnostics;

public sealed record ServidorTeste(string Nome, string Host);

public sealed record LatenciaResultado(string Nome, string Host, string Metodo, int Amostras, int Perdidos,
    double? MediaMs, double? MinMs, double? MaxMs, double? JitterMs, double PerdaPercentual);

/// <summary>Sonda de latência (abstração para testes). Retorna ms ou null em caso de timeout/falha.</summary>
public interface ILatencyProbe
{
    double? Sondar(string host, bool tcp, int timeoutMs);
}

public sealed class SystemLatencyProbe : ILatencyProbe
{
    public double? Sondar(string host, bool tcp, int timeoutMs)
    {
        try
        {
            if (!tcp)
            {
                using var ping = new Ping();
                var sw = Stopwatch.StartNew();
                var r = ping.Send(host, timeoutMs);
                sw.Stop();
                if (r.Status != IPStatus.Success) return null;
                // RoundtripTime tem resolução de 1 ms; usa o relógio local quando for 0 para não zerar o jitter.
                return r.RoundtripTime > 0 ? r.RoundtripTime : Math.Min(sw.Elapsed.TotalMilliseconds, 1.0);
            }
            using var client = new TcpClient();
            var t = Stopwatch.StartNew();
            var task = client.ConnectAsync(host, 443);
            if (!task.Wait(timeoutMs) || !client.Connected) return null;
            t.Stop();
            return t.Elapsed.TotalMilliseconds;
        }
        catch { return null; }
    }
}

/// <summary>Teste de ping/jitter/perda para servidores brasileiros. ICMP com fallback automático para TCP/443.</summary>
public sealed class LatencyService
{
    public static readonly IReadOnlyList<ServidorTeste> ServidoresBr = new[]
    {
        new ServidorTeste("Registro.br / NIC.br (SP)", "registro.br"),
        new ServidorTeste("UOL (SP)", "www.uol.com.br"),
        new ServidorTeste("Globo (RJ)", "www.globo.com"),
        new ServidorTeste("AWS São Paulo (sa-east-1)", "ec2.sa-east-1.amazonaws.com"),
        new ServidorTeste(Loc.T("Cloudflare (referência, anycast)"), "1.1.1.1"),
    };

    private readonly ILatencyProbe _probe;
    public LatencyService(ILatencyProbe? probe = null) => _probe = probe ?? new SystemLatencyProbe();

    public List<LatenciaResultado> Testar(int amostras = 10, IEnumerable<ServidorTeste>? servidores = null, int timeoutMs = 1000)
    {
        amostras = Math.Clamp(amostras, 2, 50);
        var lista = (servidores ?? ServidoresBr).ToList();
        var res = new LatenciaResultado[lista.Count];
        Parallel.For(0, lista.Count, i => res[i] = TestarUm(lista[i], amostras, timeoutMs));
        return res.ToList();
    }

    private LatenciaResultado TestarUm(ServidorTeste s, int amostras, int timeoutMs)
    {
        bool tcp = false;
        var vals = new List<double?>();
        for (int i = 0; i < amostras; i++)
        {
            var v = _probe.Sondar(s.Host, tcp, timeoutMs);
            if (v is null && i == 0 && !tcp)
            {
                // ICMP bloqueado: troca para TCP para toda a série (não mistura métodos).
                tcp = true;
                v = _probe.Sondar(s.Host, tcp, timeoutMs);
            }
            vals.Add(v);
        }
        var st = Calcular(vals);
        return new LatenciaResultado(s.Nome, s.Host, tcp ? "TCP 443" : "ICMP", amostras, st.Perdidos, st.Media, st.Min, st.Max, st.Jitter, st.PerdaPercentual);
    }

    public sealed record Estatistica(int Perdidos, double? Media, double? Min, double? Max, double? Jitter, double PerdaPercentual);

    /// <summary>Jitter = média da variação absoluta entre amostras consecutivas bem-sucedidas (RFC 3550 simplificada).</summary>
    public static Estatistica Calcular(IReadOnlyList<double?> amostras)
    {
        var ok = amostras.Where(a => a.HasValue).Select(a => a!.Value).ToList();
        int perdidos = amostras.Count - ok.Count;
        double perda = amostras.Count == 0 ? 0 : Math.Round(perdidos * 100.0 / amostras.Count, 1);
        if (ok.Count == 0) return new(perdidos, null, null, null, null, perda);
        double jitter = 0;
        if (ok.Count > 1)
        {
            for (int i = 1; i < ok.Count; i++) jitter += Math.Abs(ok[i] - ok[i - 1]);
            jitter /= ok.Count - 1;
        }
        return new(perdidos, Math.Round(ok.Average(), 1), Math.Round(ok.Min(), 1), Math.Round(ok.Max(), 1), Math.Round(jitter, 2), perda);
    }
}
