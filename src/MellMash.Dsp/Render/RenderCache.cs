using System.IO;

namespace MellMash.Dsp.Render;

public sealed class RenderCache
{
    private readonly string _cacheDir;

    public RenderCache(string? cacheDir = null)
    {
        _cacheDir = cacheDir ?? Path.Combine(
            System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData),
            "MellMash",
            "cache");
        Directory.CreateDirectory(_cacheDir);
    }

    public string GetPath(string cacheKey) => Path.Combine(_cacheDir, $"{cacheKey}.wav");

    public bool TryGet(string cacheKey, out string path)
    {
        path = GetPath(cacheKey);
        return File.Exists(path);
    }
}