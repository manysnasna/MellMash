using System;

namespace MellMash.Audio.Analysis;

/// <summary>Tempo estimation from the onset-strength envelope (autocorrelation).</summary>
public static class TempoEstimator
{
    public static double Estimate(OnsetResult onsets, int sampleRate, double minBpm = 60, double maxBpm = 200)
    {
        var env = onsets.Envelope;
        if (env.Length < 8) return 120.0;

        double hopSeconds = (double)onsets.HopSize / sampleRate;
        int minLag = Math.Max(1, (int)Math.Floor(60.0 / maxBpm / hopSeconds));
        int maxLag = Math.Min(env.Length - 2, (int)Math.Ceiling(60.0 / minBpm / hopSeconds));
        if (maxLag <= minLag) return 120.0;

        double bestScore = double.MinValue;
        int bestLag = minLag;

        for (int lag = minLag; lag <= maxLag; lag++)
        {
            double score = 0;
            for (int i = 0; i + lag < env.Length; i++)
                score += env[i] * env[i + lag];

            // Mild preference for the 70-160 BPM range so a half/double
            // tempo does not win on a technicality.
            double bpm = 60.0 / (lag * hopSeconds);
            double weight = bpm is >= 70 and <= 160 ? 1.15 : 1.0;
            score *= weight;

            if (score > bestScore)
            {
                bestScore = score;
                bestLag = lag;
            }
        }

        double result = 60.0 / (bestLag * hopSeconds);

        // Autocorrelation often locks onto half- or double-time. Fold the
        // estimate into the 80-160 BPM working window used by the grid.
        while (result < 80) result *= 2;
        while (result > 160) result /= 2;

        return Math.Clamp(result, minBpm, maxBpm);
    }

    /// <summary>Duration of one 1/8 note in samples.</summary>
    public static long EighthNoteSamples(double bpm, int sampleRate)
    {
        if (bpm <= 1) bpm = 120;
        return Math.Max(1, (long)Math.Round(sampleRate * 30.0 / bpm));
    }
}
