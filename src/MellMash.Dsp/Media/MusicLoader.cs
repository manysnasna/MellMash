using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MellMash.Dsp.Cli;

namespace MellMash.Dsp.Media;

/// <summary>
/// Decodes any input song to a cached 44.1 kHz stereo float WAV so the
/// playback mixer and analyzer always work with one predictable format.
/// </summary>
public sealed class MusicLoader
{
    private readonly FfmpegRunner _ffmpeg;
    private readonly string _cacheDir;
    private readonly int _sampleRate;

    public MusicLoader(string toolsDir, string? cacheDir = null, int sampleRate = 44100)
    {
        _ffmpeg = new FfmpegRunner(toolsDir);
        _cacheDir = cacheDir ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "MellMash", "music");
        _sampleRate = sampleRate;
        Directory.CreateDirectory(_cacheDir);
    }

    public async Task<string> DecodeAsync(string sourcePath, CancellationToken ct = default)
    {
        var info = new FileInfo(sourcePath);
        var tag = $"{info.FullName}|{info.Length}|{info.LastWriteTimeUtc.Ticks}|{_sampleRate}";
        var hash = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(tag))).ToLowerInvariant();
        var target = Path.Combine(_cacheDir, hash + ".wav");

        if (File.Exists(target))
            return target;

        var tmp = target + ".tmp.wav";
        try
        {
            await _ffmpeg.DecodeToFloat32WavAsync(sourcePath, tmp, _sampleRate, ct);
            File.Move(tmp, target, overwrite: true);
            return target;
        }
        finally
        {
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
        }
    }
}
