using System;
using System.Collections.Generic;
using MellMash.Core.Packs;

namespace MellMash.Core.Generation;

public sealed record MemeMatch(
    PackClip Clip,
    double Speed,
    long SrcInSamples,
    long SrcOutSamples,
    double Cost);

/// <summary>
/// Picks the pack clip that best covers a target duration. Memes are
/// time-stretched within [0.6, 1.6]; anything outside that range is
/// penalised so a naturally close clip wins instead of a chipmunk.
/// </summary>
public static class MemeMatcher
{
    public const double MinSpeed = 0.6;
    public const double MaxSpeed = 1.6;

    public static MemeMatch? Choose(
        long targetSamples,
        int sampleRate,
        IReadOnlyList<PackClip> clips,
        IReadOnlyCollection<string>? recentMemeIds = null,
        Random? random = null)
    {
        if (targetSamples <= 0 || sampleRate <= 0 || clips.Count == 0)
            return null;

        MemeMatch? best = null;

        foreach (var clip in clips)
        {
            var total = (long)Math.Round(clip.DurationMs / 1000.0 * sampleRate);
            if (total <= 0) continue;

            var onset = (long)Math.Round(Math.Max(0, clip.OnsetMs) / 1000.0 * sampleRate);
            if (onset >= total) onset = 0;

            var usable = total - onset;
            if (usable <= 0) continue;

            var natural = (double)usable / targetSamples;
            var speed = Math.Clamp(natural, MinSpeed, MaxSpeed);

            // How far outside the allowed stretch range the natural fit is.
            var clampPenalty = 0.0;
            if (natural > MaxSpeed) clampPenalty = 2.0 * Math.Log(natural / MaxSpeed);
            else if (natural < MinSpeed) clampPenalty = 2.0 * Math.Log(MinSpeed / natural);

            var fitPenalty = Math.Abs(Math.Log(natural));
            var repeatPenalty = recentMemeIds is not null && recentMemeIds.Contains(clip.Id) ? 0.35 : 0.0;
            var jitter = random is null ? 0.0 : random.NextDouble() * 0.05;

            var cost = fitPenalty + clampPenalty + repeatPenalty + jitter;

            if (best is null || cost < best.Cost)
            {
                var srOut = onset + (long)Math.Round(targetSamples * speed);
                if (srOut > total) srOut = total;
                if (srOut <= onset) continue;

                best = new MemeMatch(clip, speed, onset, srOut, cost);
            }
        }

        return best;
    }
}
