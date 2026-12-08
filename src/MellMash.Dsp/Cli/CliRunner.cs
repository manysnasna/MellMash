using System.Diagnostics;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace MellMash.Dsp.Cli;

public sealed class CliRunner
{
    public async Task<CliResult> RunAsync(
        string exePath,
        string args,
        string? workDir = null,
        CancellationToken ct = default)
    {
        var psi = new ProcessStartInfo
        {
            FileName = exePath,
            Arguments = args,
            WorkingDirectory = workDir ?? string.Empty,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };

        var stdout = new StringBuilder();
        var stderr = new StringBuilder();

        using var proc = new Process { StartInfo = psi };
        proc.OutputDataReceived += (_, e) => { if (e.Data is not null) stdout.AppendLine(e.Data); };
        proc.ErrorDataReceived += (_, e) => { if (e.Data is not null) stderr.AppendLine(e.Data); };

        proc.Start();
        proc.BeginOutputReadLine();
        proc.BeginErrorReadLine();

        using var reg = ct.Register(() =>
        {
            try { proc.Kill(true); } catch { }
        });

        await proc.WaitForExitAsync(ct);

        return new CliResult(proc.ExitCode, stdout.ToString(), stderr.ToString());
    }
}

public sealed record CliResult(int ExitCode, string StdOut, string StdErr)
{
    public bool Success => ExitCode == 0;
}