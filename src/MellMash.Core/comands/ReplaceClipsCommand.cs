using System;
using System.Collections.Generic;
using System.Linq;
using MellMash.Core.Model;

namespace MellMash.Core.Commands;

/// <summary>Replaces the whole clip list (used by generation) as one undo step.</summary>
public sealed class ReplaceClipsCommand : IProjectCommand
{
    private readonly List<Clip> _before;
    private readonly List<Clip> _after;

    public string Description { get; }

    public ReplaceClipsCommand(IEnumerable<Clip> clips, IEnumerable<Clip>? before = null, string description = "Generate mashup")
    {
        _after = clips.Select(c => c.Clone()).ToList();
        _before = before?.Select(c => c.Clone()).ToList() ?? [];
        Description = description;
    }

    public void Execute(Project p)
    {
        p.Clips.Clear();
        foreach (var clip in _after) p.Clips.Add(clip.Clone());
    }

    public void Undo(Project p)
    {
        p.Clips.Clear();
        foreach (var clip in _before) p.Clips.Add(clip.Clone());
    }
}
