using System;
using System.Collections.Generic;
using System.Linq;
using MellMash.Core.Model;
using MellMash.Core.Packs;

namespace MellMash.Core.Generation;

public sealed class GenerationOptions
{
    /// <summary>Fraction of detected segments to replace, 0.3..0.7 in the UI.</summary>
    public double Density { get; set; } = 0.5;

    /// <summary>Duck the song by this much while a meme plays.</summary>
    public double DuckDb { get; set; } = -10.0;

    /// <summary>Meme gain. Set to 0 so the pack's loudness (-16 LUFS) sits naturally.</summary>
    public double ClipGainDb { get; set; } = 0.0;

    /// <summary>Only replace segments at least this long.</summary>
    public long MinSegmentSamples { get; set; } = 0;

    public int Seed { get; set; } = 1;

    public bool PreferPhrases { get; set; } = true;
}

/// <summary>
/// Turns analyzed song segments into editable meme clips. The output is a
/// plain list so the caller can commit it to the project as one undo command.
/// </summary>
public static class MashupGenerator
{
    public static List<Clip> Generate(
        IReadOnlyList<TrackSegment> segments,
        IReadOnlyList<PackClip> packClips,
        int sampleRate,
        GenerationOptions? options = null)
    {
        options ??= new GenerationOptions();
        var result = new List<Clip>();
        if (segments.Count == 0 || packClips.Count == 0) return result;

        var density = Math.Clamp(options.Density, 0.0, 1.0);
        var random = new Random(options.Seed);

        var ordered = segments
            .Where(s => s.DurationSamples >= options.MinSegmentSamples)
            .OrderBy(s => s.StartSamples)
            .ToArray();

        if (ordered.Length == 0) return result;

        // Spread the selection evenly across the song instead of taking
        // only the first N segments.
        var take = Math.Max(1, (int)Math.Round(ordered.Length * density));
        var stride = (double)ordered.Length / take;

        var recent = new Queue<string>();
        for (int i = 0; i < take; i++)
        {
            var index = Math.Min(ordered.Length - 1, (int)Math.Round(i * stride));
            var segment = ordered[index];

            var candidates = packClips;
            if (options.PreferPhrases)
            {
                var phrases = packClips.Where(c => c.Tags.Any(t =>
                    t.Equals("phrase", StringComparison.OrdinalIgnoreCase))).ToArray();
                if (phrases.Length > 0) candidates = phrases;
            }

            var match = MemeMatcher.Choose(
                segment.DurationSamples, sampleRate, candidates,
                recent.Count > 0 ? recent.ToArray() : null, random);

            if (match is null)
            {
                // Fall back to the full pack if the phrase subset had nothing.
                match = MemeMatcher.Choose(
                    segment.DurationSamples, sampleRate, packClips,
                    recent.Count > 0 ? recent.ToArray() : null, random);
            }

            if (match is null) continue;

            var baseClip = new Clip
            {
                MemeId = match.Clip.Id,
                SlotStartSamples = segment.StartSamples,
                SlotEndSamples = segment.EndSamples,
                SrcInSamples = match.SrcInSamples,
                SrcOutSamples = match.SrcOutSamples,
                Speed = match.Speed,
                Pitch = 0,
                Formant = 0,
                GainDb = options.ClipGainDb,
                DuckDb = options.DuckDb,
                FadeInMs = 5,
                FadeOutMs = 15,
            };

            var baseRendered = (long)Math.Round(
                (match.SrcOutSamples - match.SrcInSamples) / Math.Max(0.01, match.Speed));
            baseClip.SlotEndSamples = Math.Min(
                segment.EndSamples,
                segment.StartSamples + Math.Max(1, baseRendered));

            result.Add(baseClip);

            // If the meme is too short even at 0.6×, repeat it back-to-back
            // so the whole original segment is covered (the user's "мем
            // перекрывает звук полностью" requirement).
            var cursor = baseClip.SlotEndSamples;

            var total = (long)Math.Round(match.Clip.DurationMs / 1000.0 * sampleRate);
            var onset = (long)Math.Round(Math.Max(0, match.Clip.OnsetMs) / 1000.0 * sampleRate);
            if (onset >= total) onset = 0;
            var usable = Math.Max(1, total - onset);

            for (int repeat = 0; repeat < 12 && cursor < segment.EndSamples; repeat++)
            {
                var remaining = segment.EndSamples - cursor;
                var speed = Math.Clamp((double)usable / remaining, MemeMatcher.MinSpeed, MemeMatcher.MaxSpeed);
                var used = Math.Min(usable, (long)Math.Round(remaining * speed));
                var repeatRendered = (long)Math.Round(used / speed);
                if (repeatRendered <= 0) break;

                var end = Math.Min(segment.EndSamples, cursor + repeatRendered);
                result.Add(new Clip
                {
                    MemeId = match.Clip.Id,
                    SlotStartSamples = cursor,
                    SlotEndSamples = end,
                    SrcInSamples = onset,
                    SrcOutSamples = onset + Math.Max(1, used),
                    Speed = speed,
                    Pitch = 0,
                    Formant = 0,
                    GainDb = options.ClipGainDb,
                    DuckDb = options.DuckDb,
                    FadeInMs = 5,
                    FadeOutMs = 15,
                });

                cursor = end;
            }

            recent.Enqueue(match.Clip.Id);
            while (recent.Count > 3) recent.Dequeue();
        }

        return result;
    }
}
