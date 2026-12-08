using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace MellMash.Audio.Waveform;

public sealed class PeaksCache
{
    private readonly string _cacheDir;

    public PeaksCache(string? cacheDir = null)
    {
        _cacheDir = cacheDir ?? Path.Combine(
            System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData),
            "MellMash", "peaks");
        Directory.CreateDirectory(_cacheDir);
    }

    public string GetPath(string sourceFile)
    {
        var hash = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(sourceFile))).ToLowerInvariant();
        return Path.Combine(_cacheDir, hash + ".peaks");
    }

    public bool TryLoad(string sourceFile, out WaveformPeaks peaks)
    {
        peaks = default!;
        var path = GetPath(sourceFile);
        if (!File.Exists(path)) return false;
        try
        {
            using var fs = File.OpenRead(path);
            peaks = WaveformPeaks.Load(fs);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public void Save(string sourceFile, WaveformPeaks peaks)
    {
        var path = GetPath(sourceFile);
        var tmp = path + ".tmp";
        using (var fs = File.Create(tmp))
            peaks.Save(fs);
        File.Move(tmp, path, overwrite: true);
    }

    public WaveformPeaks GetOrBuild(string sourceFile)
    {
        if (TryLoad(sourceFile, out var cached)) return cached;
        var samples = AudioLoader.ReadAllSamples(sourceFile);
        var built = WaveformPeaks.Build(samples, 2);
        Save(sourceFile, built);
        return built;
    }
}