using System;
using System.Globalization;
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
        var local = Path.Combine(toolsDir, "ffmpeg.exe");
        _exePath = File.Exists(local) ? local : "ffmpeg";
        _runner = runner ?? new CliRunner();
    }

    public string ExePath => _exePath;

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
        var ss = CultureInfo.InvariantCulture;
        var args = $"-y -ss {startSeconds.ToString("F6", ss)} -t {durationSeconds.ToString("F6", ss)} " +
                   $"-i \"{inputPath}\" -ac 2 -ar {sampleRate} -c:a pcm_f32le \"{outputWav}\"";
        var result = await _runner.RunAsync(_exePath, args, ct: ct);
        if (!result.Success)
            throw new IOException($"ffmpeg trim failed: {result.StdErr}");
    }

    /// <summary>
    /// Fallback renderer used when Rubber Band is not installed: independent
    /// speed (atempo) and pitch (asetrate + resample). Formant shifting is not
    /// available in this path.
    /// </summary>
    public async Task RenderAsync(
        string inputWav,
        string outputWav,
        double speed,
        double pitchSemitones,
        int sampleRate = 44100,
        CancellationToken ct = default)
    {
        speed = Math.Clamp(speed, 0.25, 4.0);
        var pitchRatio = Math.Pow(2.0, pitchSemitones / 12.0);
        var tempo = speed / pitchRatio;

        var filters = new System.Collections.Generic.List<string>();

        if (Math.Abs(pitchRatio - 1.0) > 1e-6)
        {
            filters.Add($"asetrate={Math.Round(sampleRate * pitchRatio)}");
            filters.Add($"aresample={sampleRate}");
        }

        foreach (var factor in SplitTempo(tempo))
            filters.Add($"atempo={factor.ToString("F6", CultureInfo.InvariantCulture)}");

        var filterArg = filters.Count > 0
            ? $"-af \"{string.Join(',', filters)}\" "
            : string.Empty;

        var args = $"-y -i \"{inputWav}\" {filterArg}-ac 2 -ar {sampleRate} -c:a pcm_f32le \"{outputWav}\"";
        var result = await _runner.RunAsync(_exePath, args, ct: ct);
        if (!result.Success)
            throw new IOException($"ffmpeg render failed: {result.StdErr}");
    }

    private static System.Collections.Generic.IEnumerable<double> SplitTempo(double tempo)
    {
        tempo = Math.Clamp(tempo, 0.25, 4.0);
        while (tempo < 0.5 - 1e-9)
        {
            yield return 0.5;
            tempo /= 0.5;
        }
        while (tempo > 2.0 + 1e-9)
        {
            yield return 2.0;
            tempo /= 2.0;
        }
        yield return tempo;
    }
}
