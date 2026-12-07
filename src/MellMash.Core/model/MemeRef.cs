using System;

namespace MellMash.Core.Model;

public sealed class MemeRef
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string FilePath { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;

    public long DurationSamples { get; set; }
    public long OnsetOffsetSamples { get; set; }

    public double F0MedianHz { get; set; }
    public double Lufs { get; set; } = -16.0;

    public string[] Tags { get; set; } = [];
}