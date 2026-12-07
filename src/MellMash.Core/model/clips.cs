using System;

namespace MellMash.Core.Model;

public sealed class Clip : ICloneable
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string MemeId { get; set; } = string.Empty;

    public long SlotStartSamples { get; set; }
    public long SlotEndSamples { get; set; }

    public long SrcInSamples { get; set; }
    public long SrcOutSamples { get; set; }

    public double Speed { get; set; } = 1.0;
    public double Pitch { get; set; } = 0.0;
    public double Formant { get; set; } = 0.0;
    public double GainDb { get; set; } = 0.0;
    public double DuckDb { get; set; } = -10.0;

    public double FadeInMs { get; set; } = 5.0;
    public double FadeOutMs { get; set; } = 15.0;

    public long SlotDurationSamples => SlotEndSamples - SlotStartSamples;
    public long SrcDurationSamples => SrcOutSamples - SrcInSamples;

    public void RecalcSpeedFromSlotAndSrc()
    {
        if (SlotDurationSamples <= 0 || SrcDurationSamples <= 0)
        {
            Speed = 1.0;
            return;
        }
        Speed = (double)SrcDurationSamples / SlotDurationSamples;
        Speed = Math.Clamp(Speed, 0.6, 1.6);
    }

    object ICloneable.Clone() => Clone();

    public Clip Clone() => new()
    {
        Id = Id,
        MemeId = MemeId,
        SlotStartSamples = SlotStartSamples,
        SlotEndSamples = SlotEndSamples,
        SrcInSamples = SrcInSamples,
        SrcOutSamples = SrcOutSamples,
        Speed = Speed,
        Pitch = Pitch,
        Formant = Formant,
        GainDb = GainDb,
        DuckDb = DuckDb,
        FadeInMs = FadeInMs,
        FadeOutMs = FadeOutMs,
    };
}