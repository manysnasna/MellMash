using System;
using System.Linq;
using MellMash.Audio.Analysis;
using Xunit;

namespace MellMash.Tests;

public class AnalysisTests
{
    private static float[] ClickTrack(double bpm, double seconds, int sampleRate = 44100)
    {
        var samples = (int)(seconds * sampleRate);
        var mono = new float[samples];
        var interval = (int)Math.Round(60.0 / bpm * sampleRate);
        var rng = new Random(7);

        for (int pos = 0; pos + 512 < samples; pos += interval)
        {
            for (int i = 0; i < 512; i++)
            {
                var envelope = Math.Exp(-i / 80.0);
                mono[pos + i] += (float)((rng.NextDouble() * 2 - 1) * 0.9 * envelope);
            }
        }

        return mono;
    }

    [Fact]
    public void Onset_Detector_Finds_Click_Starts()
    {
        var mono = ClickTrack(120, 5);
        var result = OnsetDetector.Detect(mono, 44100);

        Assert.True(result.Onsets.Length >= 8, $"found {result.Onsets.Length} onsets");

        for (int beat = 0; beat < 8; beat++)
        {
            var expected = beat * 22050L;
            var nearest = result.Onsets.Min(o => Math.Abs(o - expected));
            Assert.True(nearest < 60 * 44100 / 1000, $"beat {beat} off by {nearest} samples");
        }
    }

    [Fact]
    public void Tempo_Estimator_Reads_120_Bpm()
    {
        var mono = ClickTrack(120, 8);
        var onsets = OnsetDetector.Detect(mono, 44100);
        var bpm = TempoEstimator.Estimate(onsets, 44100);
        Assert.InRange(bpm, 112, 128);
    }

    [Fact]
    public void Tempo_Estimator_Folds_Fast_Tempo_Into_Working_Window()
    {
        var mono = ClickTrack(128, 8);
        var onsets = OnsetDetector.Detect(mono, 44100);
        var bpm = TempoEstimator.Estimate(onsets, 44100);
        Assert.InRange(bpm, 120, 136);
    }

    [Fact]
    public void Segment_Builder_Quantizes_To_Eighth_Notes()
    {
        var mono = ClickTrack(120, 5);
        var onsets = OnsetDetector.Detect(mono, 44100);
        var segments = SegmentBuilder.Build(mono, onsets, 44100, 120);

        Assert.NotEmpty(segments);
        var grid = TempoEstimator.EighthNoteSamples(120, 44100);
        Assert.All(segments, s =>
        {
            Assert.Equal(0, s.StartSamples % grid);
            Assert.Equal(0, s.EndSamples % grid);
            Assert.InRange(s.DurationSamples,
                (long)(44100 * 0.12), (long)(44100 * 1.6));
        });
    }

    [Fact]
    public void Mono_Downmix_Averages_Channels()
    {
        var stereo = new float[] { 1f, 0f, 0f, 1f, 0.5f, 0.5f };
        var mono = TrackAnalyzer.ToMono(stereo);
        Assert.Equal(new[] { 0.5f, 0.5f, 0.5f }, mono);
    }
}
