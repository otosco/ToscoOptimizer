using System.Runtime.InteropServices;

namespace Tosco.Core.Booster;

/// <summary>
/// Resolução do timer do Windows pedida por este processo (NtSetTimerResolution). O pedido é do processo do Tosco:
/// o Windows o desfaz sozinho quando o processo termina, mesmo em encerramento anormal, e <see cref="Liberar"/> o devolve antes disso.
/// </summary>
public interface ITimerResolution
{
    /// <summary>Pede a resolução (unidades de 100 ns; 5000 = 0,5 ms). Retorna a resolução em vigor no sistema (100 ns) ou null se o Windows recusar.</summary>
    uint? Solicitar(uint alvo100ns);

    /// <summary>Cancela o pedido feito por <see cref="Solicitar"/>. Seguro chamar sem pedido ativo.</summary>
    void Liberar();
}

public sealed class SystemTimerResolution : ITimerResolution
{
    [DllImport("ntdll.dll")]
    private static extern int NtSetTimerResolution(uint desejado, [MarshalAs(UnmanagedType.U1)] bool definir, out uint atual);

    private readonly object _lock = new();
    private bool _pedido;
    private uint _alvo;

    public uint? Solicitar(uint alvo100ns)
    {
        lock (_lock)
        {
            try
            {
                if (NtSetTimerResolution(alvo100ns, true, out var atual) != 0) return null;
                _pedido = true;
                _alvo = alvo100ns;
                return atual;
            }
            catch { return null; }
        }
    }

    public void Liberar()
    {
        lock (_lock)
        {
            if (!_pedido) return;
            try { NtSetTimerResolution(_alvo, false, out _); } catch { /* o Windows desfaz ao encerrar o processo */ }
            _pedido = false;
        }
    }
}
