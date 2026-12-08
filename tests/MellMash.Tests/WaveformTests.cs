using System.IO;
using MellMash.Audio.Waveform;
using Xunit;

namespace MellMash.Tests;

public class WaveformPeaksTests
{
    [Fact]
    public void Build_Extracts_Min_Max_Per_Block()
    {
        var samples = new float[WaveformPeaks.BlockSize * 2 * 2];
        samples[0] = -0.5f; samples[1] = 0.2f;
        samples[2] = 0.8f;  samples[3] = -0.3f;
        for (int i = 4; i < samples.Length; i++) samples[i] = 0;

        var peaks = WaveformPeaks.Build(samples, 2);
        Assert.Equal(2, peaks.BlockCount);

        Assert.Equal(-0.5f, peaks.MinL[0]);
        Assert.Equal(0.8f, peaks.MaxL[0]);
        Assert.Equal(-0.3f, peaks.MinR[0]);
        Assert.Equal(0.2f, peaks.MaxR[0]);
    }

    [Fact]
    public void GetRange_Returns_Aggregated_Extremes()
    {
        var samples = new float[WaveformPeaks.BlockSize * 2 * 4];
        samples[0] = -0.9f; samples[1] = 0.9f;
        samples[WaveformPeaks.BlockSize * 2] = 0.7f; samples[WaveformPeaks.BlockSize * 2 + 1] = -0.7f;
        samples[WaveformPeaks.BlockSize * 2 * 2] = -0.3f; samples[WaveformPeaks.BlockSize * 2 * 2 + 1] = 0.3f;

        var peaks = WaveformPeaks.Build(samples, 2);
        var (min, max) = peaks.GetRange(0, WaveformPeaks.BlockSize * 3);
        Assert.InRange(min, -0.901f, -0.899f);
        Assert.InRange(max, 0.899f, 0.901f);
    }

    [Fact]
    public void Save_Load_Roundtrip()
    {
        var samples = new float[WaveformPeaks.BlockSize * 2 * 3];
        for (int i = 0; i < samples.Length; i++) samples[i] = (i % 17 - 8) / 10f;
        var peaks = WaveformPeaks.Build(samples, 2);

        using var ms = new MemoryStream();
        peaks.Save(ms);
        ms.Position = 0;
        var loaded = WaveformPeaks.Load(ms);

        Assert.Equal(peaks.BlockCount, loaded.BlockCount);
        for (int i = 0; i < peaks.BlockCount; i++)
        {
            Assert.Equal(peaks.MinL[i], loaded.MinL[i]);
            Assert.Equal(peaks.MaxL[i], loaded.MaxL[i]);
            Assert.Equal(peaks.MinR[i], loaded.MinR[i]);
            Assert.Equal(peaks.MaxR[i], loaded.MaxR[i]);
        }
    }
}