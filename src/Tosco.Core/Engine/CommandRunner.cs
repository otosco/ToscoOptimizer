using System.Diagnostics;
using System.Text;

namespace Tosco.Core.Engine;

public sealed record CommandResult(int ExitCode, string StdOut, string StdErr)
{
    public bool Ok => ExitCode == 0;
}

/// <summary>Abstração para bcdedit/powercfg/netsh (permite fakes nos testes).</summary>
public interface ICommandRunner
{
    CommandResult Run(string exe, string args);
}

public sealed class ProcessCommandRunner : ICommandRunner
{
    private readonly int _timeoutMs;
    public ProcessCommandRunner(int timeoutMs = 30_000) => _timeoutMs = timeoutMs;

    public CommandResult Run(string exe, string args)
    {
        var psi = new ProcessStartInfo(exe, args)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        using var p = Process.Start(psi) ?? throw new InvalidOperationException("Falha ao iniciar " + exe);
        var errTask = p.StandardError.ReadToEndAsync();
        var output = p.StandardOutput.ReadToEnd();
        if (!p.WaitForExit(_timeoutMs))
        {
            try { p.Kill(true); } catch { /* já encerrou */ }
            return new CommandResult(-1, output, "timeout");
        }
        return new CommandResult(p.ExitCode, output, errTask.GetAwaiter().GetResult());
    }
}
