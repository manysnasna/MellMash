using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace MellMash.Dsp.Cli;

public sealed class RubberBandRunner
{
    private readonly string _exePath;
    private readonly CliRunner _runner;

    public RubberBandRunner(string toolsDir, CliRunner? runner = null)
    {
        var local = Path.Combine(toolsDir, "rubberband.exe");
        _exePath = local;
        _runner = runner ?? new CliRunner();
    }

    public bool Available => File.Exists(_exePath);

    public async Task RenderAsync(
        string inputWav,
        string outputWav,
        double speed,
        double pitchSemitones,
        double formantSemitones,
        CancellationToken ct = default)
    {
        var tempo = (1.0 / speed).ToString("F4", CultureInfo.InvariantCulture);
        var pitch = pitchSemitones.ToString("F2", CultureInfo.InvariantCulture);
        var formant = formantSemitones.ToString("F2", CultureInfo.InvariantCulture);

        var args = $"-t {tempo} -p {pitch} --formant {formant} -c 3 \"{inputWav}\" \"{outputWav}\"";
        var result = await _runner.RunAsync(_exePath, args, ct: ct);
        if (!result.Success)
            throw new IOException($"rubberband render failed: {result.StdErr}");
    }
}