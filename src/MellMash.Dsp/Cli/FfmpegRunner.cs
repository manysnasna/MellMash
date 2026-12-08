using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace MellMash.Dsp.Cli;

public sealed class FfmpegRunner
{
    private readonly string _exePath;
    private readonly CliRunner _runner;

    public FfmpegRunner(string toolsDir, CliRunner? runner = null)
    {
        _exePath = Path.Combine(toolsDir, "ffmpeg.exe");
        _runner = runner ?? new CliRunner();
    }

    public async Task DecodeToFloat32WavAsync(
        string inputPath,
        string outputWav,
        int sampleRate = 44100,
        CancellationToken ct = default)
    {
        var args = $"-y -i \"{inputPath}\" -ac 2 -ar {sampleRate} -c:a pcm_f32le \"{outputWav}\"";
        var result = await _runner.RunAsync(_exePath, args, ct: ct);
        if (!result.Success)
            throw new IOException($"ffmpeg decode failed: {result.StdErr}");
    }

    public async Task TrimToFloat32Async(
        string inputPath,
        string outputWav,
        double startSeconds,
        double durationSeconds,
        int sampleRate = 44100,
        CancellationToken ct = default)
    {
        var ss = System.Globalization.CultureInfo.InvariantCulture;
        var args = $"-y -ss {startSeconds.ToString("F6", ss)} -t {durationSeconds.ToString("F6", ss)} " +
                   $"-i \"{inputPath}\" -ac 2 -ar {sampleRate} -c:a pcm_f32le \"{outputWav}\"";
        var result = await _runner.RunAsync(_exePath, args, ct: ct);
        if (!result.Success)
            throw new IOException($"ffmpeg trim failed: {result.StdErr}");
    }
}