using System;
using System.IO;

namespace MellMash.Audio.Waveform;

public sealed class WaveformPeaks
{
    public const int BlockSize = 512;

    public float[] MinL { get; }
    public float[] MaxL { get; }
    public float[] MinR { get; }
    public float[] MaxR { get; }
    public int BlockCount { get; }

    private WaveformPeaks(float[] minL, float[] maxL, float[] minR, float[] maxR)
    {
        MinL = minL;
        MaxL = maxL;
        MinR = minR;
        MaxR = maxR;
        BlockCount = minL.Length;
    }

    public static WaveformPeaks Build(float[] samples, int channels)
    {
        if (channels != 2)
            throw new ArgumentException("Only stereo supported", nameof(channels));

        var frames = samples.Length / 2;
        var blocks = (frames + BlockSize - 1) / BlockSize;

        var minL = new float[blocks];
        var maxL = new float[blocks];
        var minR = new float[blocks];
        var maxR = new float[blocks];

        for (int b = 0; b < blocks; b++)
        {
            var startFrame = b * BlockSize;
            var endFrame = Math.Min(startFrame + BlockSize, frames);

            float mnL = float.MaxValue, mxL = float.MinValue;
            float mnR = float.MaxValue, mxR = float.MinValue;

            for (int f = startFrame; f < endFrame; f++)
            {
                var l = samples[f * 2];
                var r = samples[f * 2 + 1];
                if (l < mnL) mnL = l;
                if (l > mxL) mxL = l;
                if (r < mnR) mnR = r;
                if (r > mxR) mxR = r;
            }

            minL[b] = mnL;
            maxL[b] = mxL;
            minR[b] = mnR;
            maxR[b] = mxR;
        }

        return new WaveformPeaks(minL, maxL, minR, maxR);
    }

    public (float min, float max) GetRange(long startSample, long endSample)
    {
        if (BlockCount == 0) return (0, 0);

        var startBlock = (int)Math.Max(0, startSample / BlockSize);
        var endBlock = (int)Math.Min(BlockCount - 1, (endSample - 1) / BlockSize);

        float min = float.MaxValue, max = float.MinValue;
        for (int b = startBlock; b <= endBlock; b++)
        {
            if (MinL[b] < min) min = MinL[b];
            if (MaxL[b] > max) max = MaxL[b];
            if (MinR[b] < min) min = MinR[b];
            if (MaxR[b] > max) max = MaxR[b];
        }

        if (min == float.MaxValue) return (0, 0);
        return (min, max);
    }

    public void Save(Stream stream)
    {
        using var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true);
        w.Write(BlockCount);
        for (int i = 0; i < BlockCount; i++) w.Write(MinL[i]);
        for (int i = 0; i < BlockCount; i++) w.Write(MaxL[i]);
        for (int i = 0; i < BlockCount; i++) w.Write(MinR[i]);
        for (int i = 0; i < BlockCount; i++) w.Write(MaxR[i]);
    }

    public static WaveformPeaks Load(Stream stream)
    {
        using var r = new BinaryReader(stream, System.Text.Encoding.UTF8, leaveOpen: true);
        var n = r.ReadInt32();
        var minL = new float[n];
        var maxL = new float[n];
        var minR = new float[n];
        var maxR = new float[n];
        for (int i = 0; i < n; i++) minL[i] = r.ReadSingle();
        for (int i = 0; i < n; i++) maxL[i] = r.ReadSingle();
        for (int i = 0; i < n; i++) minR[i] = r.ReadSingle();
        for (int i = 0; i < n; i++) maxR[i] = r.ReadSingle();
        return new WaveformPeaks(minL, maxL, minR, maxR);
    }
}