using System;
using System.Collections.Generic;

namespace MellMash.Audio.Analysis;

/// <summary>Minimal in-place radix-2 FFT. No native dependencies.</summary>
internal static class Fft
{
    public static void Transform(float[] re, float[] im)
    {
        int n = re.Length;
        if (n == 0 || (n & (n - 1)) != 0)
            throw new ArgumentException("FFT length must be a power of two", nameof(re));

        int bits = (int)Math.Log2(n);
        for (int i = 0; i < n; i++)
        {
            int j = ReverseBits(i, bits);
            if (j > i)
            {
                (re[i], re[j]) = (re[j], re[i]);
                (im[i], im[j]) = (im[j], im[i]);
            }
        }

        for (int len = 2; len <= n; len <<= 1)
        {
            double angle = -2.0 * Math.PI / len;
            float wRe = (float)Math.Cos(angle);
            float wIm = (float)Math.Sin(angle);
            int half = len >> 1;

            for (int i = 0; i < n; i += len)
            {
                float curRe = 1.0f, curIm = 0.0f;
                for (int j = 0; j < half; j++)
                {
                    int a = i + j;
                    int b = a + half;

                    float bRe = re[b] * curRe - im[b] * curIm;
                    float bIm = re[b] * curIm + im[b] * curRe;

                    re[b] = re[a] - bRe;
                    im[b] = im[a] - bIm;
                    re[a] += bRe;
                    im[a] += bIm;

                    float nextRe = curRe * wRe - curIm * wIm;
                    curIm = curRe * wIm + curIm * wRe;
                    curRe = nextRe;
                }
            }
        }
    }

    private static int ReverseBits(int value, int bits)
    {
        int result = 0;
        for (int i = 0; i < bits; i++)
        {
            result = (result << 1) | (value & 1);
            value >>= 1;
        }
        return result;
    }
}
