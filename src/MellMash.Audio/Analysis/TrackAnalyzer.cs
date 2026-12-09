using System;
using MellMash.Core.Generation;

namespace MellMash.Audio.Analysis;

public sealed record TrackAnalysis(
    double Bpm,
    long[] Onsets,
    IReadOnlyList<TrackSegment> Segments,
    long TotalSamples);

public static class TrackAnalyzer
{
    public static TrackAnalysis Analyze(
        ReadOnlySpan<float> interleavedStereo,
        int sampleRate,
        double sensitivity = 1.4)
    {
        var mono = ToMono(interleavedStereo);
        var onsets = OnsetDetector.Detect(mono, sampleRate, sensitivity: sensitivity);
        var bpm = TempoEstimator.Estimate(onsets, sampleRate);
        var segments = SegmentBuilder.Build(mono, onsets, sampleRate, bpm);

        return new TrackAnalysis(bpm, onsets.Onsets, segments, mono.Length);
    }

    public static float[] ToMono(ReadOnlySpan<float> interleavedStereo)
    {
        var frames = interleavedStereo.Length / 2;
        var mono = new float[frames];
        for (int i = 0; i < frames; i++)
            mono[i] = 0.5f * (interleavedStereo[i * 2] + interleavedStereo[i * 2 + 1]);
        return mono;
    }
}
