using MellMash.Core.Model;

namespace MellMash.Core.Commands;

/// <summary>Loads or replaces the background song.</summary>
public sealed class SetMusicCommand : IProjectCommand
{
    private readonly string? _path;
    private readonly string? _beforePath;
    private readonly long _beforeOffset;
    private readonly double _beforeGain;

    public string Description => "Load music";

    public SetMusicCommand(Project project, string? path)
    {
        _path = path;
        _beforePath = project.MusicPath;
        _beforeOffset = project.MusicOffsetSamples;
        _beforeGain = project.MusicGainDb;
    }

    public void Execute(Project p)
    {
        p.MusicPath = _path;
        p.MusicOffsetSamples = 0;
        p.MusicGainDb = 0;
    }

    public void Undo(Project p)
    {
        p.MusicPath = _beforePath;
        p.MusicOffsetSamples = _beforeOffset;
        p.MusicGainDb = _beforeGain;
    }
}
