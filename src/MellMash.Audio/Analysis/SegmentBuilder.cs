using System;
using System.Collections.Generic;
using System.Linq;
using MellMash.Core.Generation;

namespace MellMash.Audio.Analysis;

/// <summary>
/// Turns onsets into candidate "word / loud sound" slots aligned to the
/// 1/8 grid. The generator later picks a fraction of them.
/// </summary>
public static class SegmentBuilder
{
    public const double MinDurationMs = 120.0;
    public const double MaxDurationMs = 1600.0;
    public const double SilenceDb = -45.0;

    public static IReadOnlyList<TrackSegment> Build(
        ReadOnlySpan<float> mono,
        OnsetResult onsets,
        int sampleRate,
        double bpm,
        double minDurationMs = MinDurationMs,
        double maxDurationMs = MaxDurationMs)
    {
        var result = new List<TrackSegment>();
        if (onsets.Onsets.Length == 0 || mono.Length == 0) return result;

        var grid = TempoEstimator.EighthNoteSamples(bpm, sampleRate);
        var minDur = (long)(sampleRate * minDurationMs / 1000.0);
        var maxDur = (long)(sampleRate * maxDurationMs / 1000.0);

        var starts = onsets.Onsets
            .Select(s => Quantize(s, grid))
            .Distinct()
            .OrderBy(s => s)
            .ToArray();

        for (int i = 0; i < starts.Length; i++)
        {
            var rawEnd = i + 1 < starts.Length ? starts[i + 1] : starts[i] + grid * 2;
            var start = starts[i];
            var end = Quantize(rawEnd, grid);

            if (end - start < grid) end = start + grid;
            var duration = end - start;

            if (duration < minDur || duration > maxDur) continue;
            if (start < 0 || end > mono.Length) continue;

            var rms = RmsDb(mono.Slice((int)start, (int)duration));
            if (rms < SilenceDb) continue;

            result.Add(new TrackSegment(start, end, rms));
        }

        return result
            .OrderBy(s => s.StartSamples)
            .GroupBy(s => s.StartSamples)
            .Select(g => g.First())
            .ToArray();
    }

    private static long Quantize(long sample, long grid) =>
        (long)Math.Round((double)sample / grid) * grid;

    private static double RmsDb(ReadOnlySpan<float> samples)
    {
        double sum = 0;
        for (int i = 0; i < samples.Length; i++)
            sum += samples[i] * (double)samples[i];
        var rms = Math.Sqrt(sum / samples.Length);
        return 20.0 * Math.Log10(Math.Max(rms, 1e-9));
    }
}
