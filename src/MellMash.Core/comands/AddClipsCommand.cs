using System.Collections.Generic;
using System.Linq;
using MellMash.Core.Model;

namespace MellMash.Core.Commands;

/// <summary>Adds a batch of clips (for example an auto-generation result) as one undo step.</summary>
public sealed class AddClipsCommand : IProjectCommand
{
    private readonly List<Clip> _clips;

    public string Description { get; }
    public IReadOnlyList<Clip> Clips => _clips;

    public AddClipsCommand(IEnumerable<Clip> clips, string description = "Generate mashup")
    {
        _clips = clips.Select(c => c.Clone()).ToList();
        Description = description;
    }

    public void Execute(Project p)
    {
        foreach (var clip in _clips)
            p.Clips.Add(clip.Clone());
    }

    public void Undo(Project p)
    {
        var ids = _clips.Select(c => c.Id).ToHashSet();
        p.Clips.RemoveAll(c => ids.Contains(c.Id));
    }
}
