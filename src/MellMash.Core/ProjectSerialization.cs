using System;
using System.IO;
using System.Text.Json;
using MellMash.Core.Model;

namespace MellMash.Core;

public static class ProjectSerialization
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static void Save(Project project, string path)
    {
        if (project.SchemaVersion != Project.CurrentSchemaVersion)
            throw new InvalidOperationException(
                $"Cannot save schema {project.SchemaVersion}, expected {Project.CurrentSchemaVersion}");

        var json = JsonSerializer.Serialize(project, Options);
        var dir = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        var tmp = path + ".tmp";
        File.WriteAllText(tmp, json);
        File.Move(tmp, path, overwrite: true);
    }

    public static Project Load(string path)
    {
        var json = File.ReadAllText(path);
        var project = JsonSerializer.Deserialize<Project>(json, Options)
                      ?? throw new InvalidDataException("Empty project file");

        if (project.SchemaVersion > Project.CurrentSchemaVersion)
            throw new NotSupportedException(
                $"Project schema {project.SchemaVersion} is newer than app schema {Project.CurrentSchemaVersion}");

        return project;
    }
}