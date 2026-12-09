using System;
using MellMash.Core.Model;

namespace MellMash.Core.Commands;

/// <summary>Splits one clip at a timeline sample, preserving playback speed.</summary>
public sealed class SplitClipCommand : IProjectCommand
{
    private readonly Guid _originalId;
    private readonly int _index;
    private readonly Clip _original;
    private readonly Clip _left;
    private readonly Clip _right;

    public string Description => "Split clip";
    public Clip Left => _left;
    public Clip Right => _right;

    public SplitClipCommand(Clip original, long splitSample)
    {
        if (splitSample <= original.SlotStartSamples || splitSample >= original.SlotEndSamples)
            throw new ArgumentOutOfRangeException(nameof(splitSample), "Split point is outside the clip");

        _originalId = original.Id;
        _original = original.Clone();

        var slotDuration = (double)original.SlotDurationSamples;
        var ratio = (splitSample - original.SlotStartSamples) / slotDuration;
        var srcSplit = original.SrcInSamples +
                       (long)Math.Round(original.SrcDurationSamples * ratio);

        _left = original.Clone();
        _left.Id = Guid.NewGuid();
        _left.SlotEndSamples = splitSample;
        _left.SrcOutSamples = srcSplit;

        _right = original.Clone();
        _right.Id = Guid.NewGuid();
        _right.SlotStartSamples = splitSample;
        _right.SrcInSamples = srcSplit;

        _index = -1;
    }

    public SplitClipCommand(Project project, Guid clipId, long splitSample)
        : this(project.FindClip(clipId) ?? throw new InvalidOperationException($"Clip {clipId} not found"), splitSample)
    {
        _index = project.Clips.FindIndex(c => c.Id == clipId);
    }

    public void Execute(Project p)
    {
        var index = _index >= 0 ? _index : p.Clips.FindIndex(c => c.Id == _originalId);
        if (index < 0) index = p.Clips.Count;
        p.Clips.RemoveAll(c => c.Id == _originalId);
        index = Math.Min(index, p.Clips.Count);
        p.Clips.Insert(index, _left.Clone());
        p.Clips.Insert(index + 1, _right.Clone());
    }

    public void Undo(Project p)
    {
        p.Clips.RemoveAll(c => c.Id == _left.Id || c.Id == _right.Id);
        var index = Math.Min(_index >= 0 ? _index : p.Clips.Count, p.Clips.Count);
        p.Clips.Insert(index, _original.Clone());
    }
}
