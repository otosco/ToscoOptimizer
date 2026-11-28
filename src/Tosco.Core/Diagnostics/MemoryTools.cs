using System.Runtime.InteropServices;

namespace Tosco.Core.Diagnostics;

/// <summary>Divisão da RAM física (MB). Ativa = em uso por processos/sistema; Standby = cache reaproveitável.</summary>
public sealed record MemoriaInfo(double TotalMb, double AtivaMb, double StandbyMb, double ModificadaMb, double LivreMb)
{
    public double StandbyPercentual => TotalMb <= 0 ? 0 : Math.Round(StandbyMb / TotalMb * 100, 1);
}

public sealed record LimpezaStandbyResult(bool Ok, string Mensagem, double StandbyAntesMb, double StandbyDepoisMb)
{
    public double LiberadoMb => Math.Max(0, Math.Round(StandbyAntesMb - StandbyDepoisMb, 1));
}

/// <summary>Abstração de leitura/limpeza de memória (permite fakes nos testes).</summary>
public interface IMemoryTools
{
    MemoriaInfo? Ler();
    /// <summary>Esvazia a Standby List. Retorna (ok, mensagem de erro/sucesso).</summary>
    (bool Ok, string Mensagem) LimparStandby();
}

/// <summary>Implementação real via NtQuerySystemInformation / NtSetSystemInformation (SystemMemoryListInformation).</summary>
public sealed class SystemMemoryTools : IMemoryTools
{
    private const int SystemMemoryListInformation = 80;
    private const int MemoryPurgeStandbyList = 4;
    private const int PageSize = 4096;

    [DllImport("ntdll.dll")]
    private static extern int NtQuerySystemInformation(int classe, byte[] buffer, int tamanho, out int retorno);

    [DllImport("ntdll.dll")]
    private static extern int NtSetSystemInformation(int classe, ref int info, int tamanho);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool OpenProcessToken(IntPtr processo, uint acesso, out IntPtr token);

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool LookupPrivilegeValue(string? sistema, string nome, out long luid);

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct TokenPrivileges { public int Count; public long Luid; public int Atributos; }

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool AdjustTokenPrivileges(IntPtr token, bool desabilitarTodos, ref TokenPrivileges novo, int tamanho, IntPtr anterior, IntPtr retorno);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentProcess();

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr h);

    [StructLayout(LayoutKind.Sequential)]
    private struct MEMORYSTATUSEX
    {
        public uint dwLength; public uint dwMemoryLoad; public ulong ullTotalPhys; public ulong ullAvailPhys;
        public ulong ullTotalPageFile; public ulong ullAvailPageFile; public ulong ullTotalVirtual; public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX m);

    /// <summary>Interpreta a estrutura SYSTEM_MEMORY_LIST_INFORMATION (176 bytes). Exposto para teste.</summary>
    public static MemoriaInfo Interpretar(byte[] b, double totalMb)
    {
        // ZeroPageCount, FreePageCount, ModifiedPageCount, ModifiedNoWritePageCount, BadPageCount (5 x ulong),
        // PageCountByPriority[8], RepurposedPagesByPriority[8], ModifiedPageCountPageFile.
        ulong U(int i) => BitConverter.ToUInt64(b, i * 8);
        double Mb(ulong pages) => pages * (double)PageSize / 1048576.0;
        var livre = Mb(U(0) + U(1));
        var modificada = Mb(U(2) + U(3));
        ulong standbyPages = 0;
        for (int i = 0; i < 8; i++) standbyPages += U(5 + i);
        var standby = Mb(standbyPages);
        var ativa = Math.Max(0, totalMb - livre - standby - modificada);
        return new MemoriaInfo(Math.Round(totalMb, 0), Math.Round(ativa, 0), Math.Round(standby, 0), Math.Round(modificada, 0), Math.Round(livre, 0));
    }

    public MemoriaInfo? Ler()
    {
        try
        {
            var ms = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
            if (!GlobalMemoryStatusEx(ref ms)) return null;
            var buf = new byte[176];
            if (NtQuerySystemInformation(SystemMemoryListInformation, buf, buf.Length, out _) != 0) return null;
            return Interpretar(buf, ms.ullTotalPhys / 1048576.0);
        }
        catch { return null; }
    }

    public (bool Ok, string Mensagem) LimparStandby()
    {
        try
        {
            if (!HabilitarPrivilegio("SeProfileSingleProcessPrivilege"))
                return (false, Loc.T("Sem o privilégio SeProfileSingleProcessPrivilege. Execute o Tosco como Administrador."));
            int comando = MemoryPurgeStandbyList;
            int rc = NtSetSystemInformation(SystemMemoryListInformation, ref comando, sizeof(int));
            return rc == 0 ? (true, Loc.T("Standby List esvaziada.")) : (false, Loc.T("NtSetSystemInformation retornou 0x{0:X8}.", rc));
        }
        catch (Exception ex) { return (false, ex.Message); }
    }

    private static bool HabilitarPrivilegio(string nome)
    {
        if (!OpenProcessToken(GetCurrentProcess(), 0x0020 | 0x0008, out var token)) return false; // ADJUST_PRIVILEGES | QUERY
        try
        {
            if (!LookupPrivilegeValue(null, nome, out var luid)) return false;
            var tp = new TokenPrivileges { Count = 1, Luid = luid, Atributos = 2 }; // SE_PRIVILEGE_ENABLED
            if (!AdjustTokenPrivileges(token, false, ref tp, 0, IntPtr.Zero, IntPtr.Zero)) return false;
            return Marshal.GetLastWin32Error() == 0; // ERROR_NOT_ALL_ASSIGNED (1300) => sem privilégio
        }
        finally { CloseHandle(token); }
    }
}
