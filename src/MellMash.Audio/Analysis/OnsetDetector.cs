using System;
using System.Collections.Generic;
using System.Linq;

namespace MellMash.Audio.Analysis;

public sealed record OnsetResult(
    long[] Onsets,
    float[] Envelope,
    int HopSize,
    int FrameSize);

/// <summary>
/// Spectral-flux onset detection (the same idea as aubio's
/// <c>onset -O specflux</c>, but dependency-free). Works on mono samples.
/// </summary>
public static class OnsetDetector
{
    public const int DefaultFrameSize = 1024;
    public const int DefaultHopSize = 512;
    public const double MinOnsetIntervalMs = 80.0;

    public static OnsetResult Detect(
        ReadOnlySpan<float> mono,
        int sampleRate,
        int frameSize = DefaultFrameSize,
        int hopSize = DefaultHopSize,
        double sensitivity = 1.4)
    {
        if (mono.Length == 0)
            return new OnsetResult([], [], hopSize, frameSize);

        var window = new float[frameSize];
        for (int i = 0; i < frameSize; i++)
            window[i] = 0.5f - 0.5f * (float)Math.Cos(2.0 * Math.PI * i / (frameSize - 1));

        int frames = mono.Length <= frameSize
            ? 1
            : 1 + (mono.Length - frameSize) / hopSize;

        var envelope = new float[frames];
        var prev = new float[frameSize / 2];
        var re = new float[frameSize];
        var im = new float[frameSize];

        for (int f = 0; f < frames; f++)
        {
            int offset = f * hopSize;
            Array.Clear(re);
            Array.Clear(im);

            for (int i = 0; i < frameSize; i++)
            {
                int idx = offset + i;
                re[i] = idx < mono.Length ? mono[idx] * window[i] : 0f;
            }

            Fft.Transform(re, im);

            double flux = 0;
            for (int k = 0; k < frameSize / 2; k++)
            {
                float mag = MathF.Sqrt(re[k] * re[k] + im[k] * im[k]);
                float diff = mag - prev[k];
                if (diff > 0) flux += diff;
                prev[k] = mag;
            }

            envelope[f] = (float)flux;
        }

        Normalize(envelope);
        var onsets = PickPeaks(envelope, sampleRate, hopSize, sensitivity);
        return new OnsetResult(onsets, envelope, hopSize, frameSize);
    }

    private static void Normalize(float[] envelope)
    {
        float max = 0;
        for (int i = 0; i < envelope.Length; i++)
            if (envelope[i] > max) max = envelope[i];
        if (max <= 1e-9f) return;
        for (int i = 0; i < envelope.Length; i++)
            envelope[i] /= max;
    }

    private static long[] PickPeaks(
        float[] envelope,
        int sampleRate,
        int hopSize,
        double sensitivity)
    {
        if (envelope.Length < 3) return [];

        const int window = 16;
        var sorted = new float[Math.Min(window * 2 + 1, envelope.Length)];
        var onsets = new List<long>();
        var minGap = (long)(sampleRate * MinOnsetIntervalMs / 1000.0);
        long last = long.MinValue;

        for (int i = 0; i < envelope.Length; i++)
        {
            int from = Math.Max(0, i - window);
            int to = Math.Min(envelope.Length - 1, i + window);
            int n = 0;
            for (int j = from; j <= to; j++) sorted[n++] = envelope[j];
            Array.Sort(sorted, 0, n);
            float median = sorted[n / 2];
            float threshold = median * (float)sensitivity + 0.01f;

            float prev = i > 0 ? envelope[i - 1] : 0f;
            float next = i + 1 < envelope.Length ? envelope[i + 1] : 0f;
            bool isPeak = envelope[i] > threshold &&
                          envelope[i] >= prev &&
                          envelope[i] >= next;
            if (!isPeak) continue;

            long sample = (long)i * hopSize;
            if (last != long.MinValue && sample - last < minGap) continue;

            onsets.Add(sample);
            last = sample;
        }

        return onsets.ToArray();
    }
}
