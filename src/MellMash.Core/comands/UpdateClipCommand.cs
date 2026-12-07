using System;
using MellMash.Core.Model;

namespace MellMash.Core.Commands;

public sealed class UpdateClipCommand : IProjectCommand
{
    private readonly Guid _clipId;
    private readonly Clip _before;
    private readonly Clip _after;
    public string Description { get; }

    public UpdateClipCommand(Guid clipId, Clip before, Clip after, string description = "Edit clip")
    {
        if (before.Id != clipId || after.Id != clipId)
            throw new ArgumentException("Clip id mismatch");
        _clipId = clipId;
        _before = before.Clone();
        _after = after.Clone();
        Description = description;
    }

    public void Execute(Project p)
    {
        var target = p.FindClip(_clipId)
            ?? throw new InvalidOperationException($"Clip {_clipId} not found");
        Apply(target, _after);
    }

    public void Undo(Project p)
    {
        var target = p.FindClip(_clipId)
            ?? throw new InvalidOperationException($"Clip {_clipId} not found");
        Apply(target, _before);
    }

    private static void Apply(Clip dst, Clip src)
    {
        dst.MemeId = src.MemeId;
        dst.SlotStartSamples = src.SlotStartSamples;
        dst.SlotEndSamples = src.SlotEndSamples;
        dst.SrcInSamples = src.SrcInSamples;
        dst.SrcOutSamples = src.SrcOutSamples;
        dst.Speed = src.Speed;
        dst.Pitch = src.Pitch;
        dst.Formant = src.Formant;
        dst.GainDb = src.GainDb;
        dst.DuckDb = src.DuckDb;
        dst.FadeInMs = src.FadeInMs;
        dst.FadeOutMs = src.FadeOutMs;
    }
}