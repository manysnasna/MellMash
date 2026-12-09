using System;
using System.IO;
using System.Linq;
using MellMash.Core.Packs;

namespace MellMash.App.Services;

public static class AppPaths
{
    public const string TelegramUrl = "https://t.me/MellMash_audio";

    public static string DataDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "MellMash");

    public static string PacksDirectory => Path.Combine(DataDirectory, "packs");

    public static string OfficialPackDirectory => Path.Combine(PacksDirectory, "official");

    public static string CacheDirectory => Path.Combine(DataDirectory, "cache");

    public static string ToolsDirectory
    {
        get
        {
            var local = Path.Combine(AppContext.BaseDirectory, "tools");
            if (Directory.Exists(local)) return local;

            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            for (int i = 0; i < 8 && dir is not null; i++, dir = dir.Parent)
            {
                if (File.Exists(Path.Combine(dir.FullName, "MellMash.slnx")))
                    return Path.Combine(dir.FullName, "tools");
            }

            return local;
        }
    }

    public static PackLibrary? TryLoadOfficialPack()
    {
        try
        {
            if (File.Exists(Path.Combine(OfficialPackDirectory, PackLibrary.ManifestFileName)))
                return PackLibrary.LoadFromDirectory(OfficialPackDirectory);
        }
        catch
        {
        }
        return null;
    }

    /// <summary>Imports a pack zip, replacing the installed official pack atomically.</summary>
    public static PackLibrary InstallPackZip(string zipPath)
    {
        Directory.CreateDirectory(PacksDirectory);
        var temp = Path.Combine(PacksDirectory, "import-" + Guid.NewGuid().ToString("N"));
        var backup = Path.Combine(PacksDirectory, "old-" + Guid.NewGuid().ToString("N"));

        try
        {
            PackLibrary.ImportZip(zipPath, temp);

            if (Directory.Exists(OfficialPackDirectory))
                Directory.Move(OfficialPackDirectory, backup);

            try
            {
                Directory.Move(temp, OfficialPackDirectory);
            }
            catch
            {
                if (!Directory.Exists(OfficialPackDirectory) && Directory.Exists(backup))
                    Directory.Move(backup, OfficialPackDirectory);
                throw;
            }

            try { if (Directory.Exists(backup)) Directory.Delete(backup, recursive: true); } catch { }

            return PackLibrary.LoadFromDirectory(OfficialPackDirectory);
        }
        catch
        {
            try { if (Directory.Exists(temp)) Directory.Delete(temp, true); } catch { }
            try
            {
                if (!Directory.Exists(OfficialPackDirectory) && Directory.Exists(backup))
                    Directory.Move(backup, OfficialPackDirectory);
            }
            catch
            {
            }
            throw;
        }
    }
}
