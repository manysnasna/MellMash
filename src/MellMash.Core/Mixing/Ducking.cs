using System;
using System.Collections.Generic;
using MellMash.Core.Model;

namespace MellMash.Core.Mixing;

/// <summary>
/// Side-chain style ducking of the background song under meme clips.
/// Pure math, no audio dependencies, so it is easy to unit test.
/// </summary>
public static class Ducking
{
    public const double AttackMs = 15.0;
    public const double ReleaseMs = 150.0;

    /// <summary>Linear gain of the background at <paramref name="sample"/>.</summary>
    public static float GainAt(
        long sample,
        IReadOnlyList<Clip> clips,
        int sampleRate)
    {
        var gain = 1.0f;
        var attack = Math.Max(1, (int)Math.Round(sampleRate * AttackMs / 1000.0));
        var release = Math.Max(1, (int)Math.Round(sampleRate * ReleaseMs / 1000.0));

        for (int i = 0; i < clips.Count; i++)
        {
            var clip = clips[i];
            var duckDb = clip.DuckDb;
            if (duckDb >= 0) continue;
            if (clip.SlotEndSamples <= clip.SlotStartSamples) continue;

            var target = (float)Math.Pow(10.0, duckDb / 20.0);
            float local;

            if (sample < clip.SlotStartSamples || sample >= clip.SlotEndSamples + release)
                continue;
            else if (sample < clip.SlotStartSamples + attack)
            {
                var t = (float)(sample - clip.SlotStartSamples) / attack;
                local = 1.0f + (target - 1.0f) * t;
            }
            else if (sample < clip.SlotEndSamples)
                local = target;
            else
            {
                var t = (float)(sample - clip.SlotEndSamples) / release;
                local = target + (1.0f - target) * t;
            }

            if (local < gain) gain = local;
        }

        return gain;
    }

    /// <summary>
    /// Fills <paramref name="destination"/> with one gain value per frame.
    /// </summary>
    public static void BuildEnvelope(
        Span<float> destination,
        long startSample,
        IReadOnlyList<Clip> clips,
        int sampleRate)
    {
        for (int i = 0; i < destination.Length; i++)
            destination[i] = GainAt(startSample + i, clips, sampleRate);
    }
}
