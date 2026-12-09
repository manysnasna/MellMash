using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using MellMash.Audio.Waveform;
using MellMash.Core.Mixing;
using MellMash.Core.Model;
using NAudio.Wave;

namespace MellMash.Audio.Export;

/// <summary>
/// Offline mixdown of the song plus rendered meme clips, including the same
/// ducking envelope the live mixer uses. Output is 32-bit float stereo WAV,
/// peak-normalised to -1 dBFS.
/// </summary>
public static class OfflineMixer
{
    public const double TargetPeakDbfs = -1.0;

    public static void MixToWav(
        Project project,
        IReadOnlyDictionary<Guid, string> renderedClipPaths,
        string outputWav,
        IProgress<double>? progress = null,
        CancellationToken ct = default)
    {
        var sampleRate = project.SampleRate;
        var music = project.MusicPath is not null && File.Exists(project.MusicPath)
            ? AudioLoader.ReadAllSamples(project.MusicPath)
            : [];

        long musicFrames = music.Length / 2;
        long end = musicFrames;
        foreach (var clip in project.Clips)
            if (clip.SlotEndSamples > end) end = clip.SlotEndSamples;

        if (end <= 0)
            throw new InvalidOperationException("Nothing to export");

        progress?.Report(0.02);
        var mix = new float[end * 2];

        // Background song with ducking.
        var duckGain = new float[end];
        Array.Fill(duckGain, 1.0f);
        BuildDuckGain(project, duckGain, sampleRate);

        var musicGain = (float)Math.Pow(10.0, project.MusicGainDb / 20.0);
        for (long f = 0; f < musicFrames; f++)
        {
            if ((f & 0xFFFF) == 0) ct.ThrowIfCancellationRequested();
            var g = musicGain * duckGain[f];
            mix[f * 2] = music[f * 2] * g;
            mix[f * 2 + 1] = music[f * 2 + 1] * g;
        }

        progress?.Report(0.35);

        // Meme clips, rendered to their final speed/pitch.
        int index = 0;
        foreach (var clip in project.Clips)
        {
            ct.ThrowIfCancellationRequested();
            index++;

            if (renderedClipPaths.TryGetValue(clip.Id, out var path) && File.Exists(path))
            {
                var rendered = AudioLoader.ReadAllSamples(path);
                var clipGain = (float)Math.Pow(10.0, clip.GainDb / 20.0);
                long start = Math.Max(0, clip.SlotStartSamples);
                long framesToAdd = Math.Min(rendered.Length / 2, end - start);

                for (long f = 0; f < framesToAdd; f++)
                {
                    long dst = (start + f) * 2;
                    mix[dst] += rendered[f * 2] * clipGain;
                    mix[dst + 1] += rendered[f * 2 + 1] * clipGain;
                }
            }

            progress?.Report(0.35 + 0.55 * index / Math.Max(1, project.Clips.Count));
        }

        // Peak-normalise to -1 dBFS.
        float peak = 0;
        for (int i = 0; i < mix.Length; i++)
        {
            var a = Math.Abs(mix[i]);
            if (a > peak) peak = a;
        }

        var ceiling = (float)Math.Pow(10.0, TargetPeakDbfs / 20.0);
        var scale = peak > ceiling ? ceiling / peak : 1.0f;
        if (scale != 1.0f)
            for (int i = 0; i < mix.Length; i++) mix[i] *= scale;

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outputWav))!);
        using var writer = new WaveFileWriter(outputWav, WaveFormat.CreateIeeeFloatWaveFormat(sampleRate, 2));

        const int chunk = 1 << 16;
        for (int offset = 0; offset < mix.Length; offset += chunk * 2)
        {
            ct.ThrowIfCancellationRequested();
            var count = Math.Min(chunk * 2, mix.Length - offset);
            writer.WriteSamples(mix, offset, count);
        }

        progress?.Report(1.0);
    }

    private static void BuildDuckGain(Project project, float[] gain, int sampleRate)
    {
        var attack = Math.Max(1, (int)Math.Round(sampleRate * Ducking.AttackMs / 1000.0));
        var release = Math.Max(1, (int)Math.Round(sampleRate * Ducking.ReleaseMs / 1000.0));

        foreach (var clip in project.Clips)
        {
            var duckDb = clip.DuckDb;
            if (duckDb >= 0) continue;
            if (clip.SlotEndSamples <= clip.SlotStartSamples) continue;

            var target = (float)Math.Pow(10.0, duckDb / 20.0);
            long from = Math.Max(0, clip.SlotStartSamples);
            long to = Math.Min(gain.Length, clip.SlotEndSamples + release);

            for (long s = from; s < to; s++)
            {
                float local;
                if (s < clip.SlotStartSamples + attack)
                {
                    var t = (float)(s - clip.SlotStartSamples) / attack;
                    local = 1.0f + (target - 1.0f) * t;
                }
                else if (s < clip.SlotEndSamples)
                    local = target;
                else
                {
                    var t = (float)(s - clip.SlotEndSamples) / release;
                    local = target + (1.0f - target) * t;
                }

                if (local < gain[s]) gain[s] = local;
            }
        }
    }
}
