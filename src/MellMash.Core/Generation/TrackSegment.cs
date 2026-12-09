namespace MellMash.Core.Generation;

/// <summary>A slice of the source song that may be replaced with a meme.</summary>
public readonly record struct TrackSegment(long StartSamples, long EndSamples, double RmsDb = 0)
{
    public long DurationSamples => EndSamples - StartSamples;
}
