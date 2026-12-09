using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading.Tasks;
using MellMash.Audio.Analysis;
using MellMash.Audio.Export;
using MellMash.Audio.Waveform;
using MellMash.Core.Generation;
using MellMash.Core.Model;
using MellMash.Core.Packs;
using MellMash.Dsp.Media;
using MellMash.Dsp.Render;
using NAudio.Wave;
using Xunit;

namespace MellMash.Tests;

/// <summary>
/// Full pipeline with real WAV files and ffmpeg: analyze a synthetic song,
/// match pack memes, render with time-stretch and export a mixdown.
/// </summary>
public class EndToEndTests
{
    private const int Sr = 44100;

    private static bool FfmpegAvailable()
    {
        try
        {
            var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = "ffmpeg",
                Arguments = "-version",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            });
            p!.WaitForExit(5000);
            return p.ExitCode == 0;
        }
        catch
        {
            return false;
        }
    }

    [Fact]
    public async Task Song_To_Pack_To_Generated_Mix()
    {
        if (!FfmpegAvailable()) return;

        var root = Path.Combine(Path.GetTempPath(), "MellMashE2E_" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(root);

            var songPath = Path.Combine(root, "song.wav");
            WriteSong(songPath, seconds: 6);

            // Build a tiny pack with two "memes".
            var packSrc = Path.Combine(root, "packsrc");
            Directory.CreateDirectory(Path.Combine(packSrc, "audio"));
            WriteMeme(Path.Combine(packSrc, "audio", "001.wav"), 0.92, 220);
            WriteMeme(Path.Combine(packSrc, "audio", "002.wav"), 0.60, 330);

            File.WriteAllText(Path.Combine(packSrc, "manifest.json"), """
            {
              "formatVersion": 1,
              "name": "E2E Pack",
              "version": 1,
              "author": "tests",
              "sampleRate": 44100,
              "clips": [
                { "id": "001", "file": "audio/001.wav", "label": "баба чай", "tags": ["phrase"], "durationMs": 920, "onsetMs": 45 },
                { "id": "002", "file": "audio/002.wav", "label": "смех", "tags": ["phrase"], "durationMs": 600, "onsetMs": 20 }
              ]
            }
            """);

            var zipPath = Path.Combine(root, "pack.zip");
            ZipFile.CreateFromDirectory(packSrc, zipPath);
            var pack = PackLibrary.ImportZip(zipPath, Path.Combine(root, "pack"));
            Assert.Equal(2, pack.Clips.Count);

            // Decode + analyze.
            var loader = new MusicLoader("", Path.Combine(root, "musiccache"));
            var decoded = await loader.DecodeAsync(songPath);
            var samples = AudioLoader.ReadAllSamples(decoded);
            var analysis = TrackAnalyzer.Analyze(samples, Sr);

            Assert.InRange(analysis.Bpm, 100, 140);
            Assert.NotEmpty(analysis.Segments);

            var clips = MashupGenerator.Generate(
                analysis.Segments, pack.Clips, Sr,
                new GenerationOptions { Density = 0.6, Seed = 5 });

            Assert.NotEmpty(clips);

            // Render generated clips (ffmpeg fallback because rubberband is absent).
            using var engine = new RenderEngine(
                "", Path.Combine(root, "unused"),
                new RenderCache(Path.Combine(root, "rendercache")),
                workerCount: 2,
                memePathResolver: id => pack.GetAudioPath(id),
                sampleRate: Sr);

            var rendered = new Dictionary<Guid, string>();
            foreach (var clip in clips)
                rendered[clip.Id] = await engine.RenderAsync(clip);

            Assert.All(rendered.Values, p => Assert.True(File.Exists(p)));

            var first = clips[0];
            using (var reader = new AudioFileReader(rendered[first.Id]))
            {
                var frames = reader.Length / (reader.WaveFormat.BitsPerSample / 8) / reader.WaveFormat.Channels;
                var expected = first.SlotDurationSamples;
                Assert.InRange(frames, expected * 0.8, expected * 1.2);
            }

            // Export.
            var output = Path.Combine(root, "mix.wav");
            OfflineMixer.MixToWav(new Project
            {
                SampleRate = Sr,
                MusicPath = decoded,
                MusicOffsetSamples = 0,
                Clips = clips,
            }, rendered, output);

            Assert.True(File.Exists(output));
            Assert.True(new FileInfo(output).Length > 1024);
        }
        finally
        {
            try { Directory.Delete(root, true); } catch { }
        }
    }

    private static void WriteSong(string path, double seconds)
    {
        var frames = (int)(seconds * Sr);
        var data = new float[frames * 2];
        var rng = new Random(1);

        for (int i = 0; i < frames; i++)
        {
            double t = (double)i / Sr;

            // Kick on every beat (120 BPM).
            double beatPhase = t % 0.5;
            double kick = 0;
            if (beatPhase < 0.15)
                kick = Math.Sin(2 * Math.PI * 55 * beatPhase) * Math.Exp(-beatPhase * 28) * 0.8;

            // "Vocal" phrase: 300 Hz with vibrato, gated 0.25..0.75 of each second.
            double gate = (t % 1.0) is > 0.2 and < 0.8 ? 1 : 0;
            double vocal = Math.Sin(2 * Math.PI * 300 * t + 0.3 * Math.Sin(2 * Math.PI * 6 * t)) * 0.22 * gate;

            double noise = (rng.NextDouble() * 2 - 1) * 0.01;
            var s = (float)(kick + vocal + noise);

            data[i * 2] = s;
            data[i * 2 + 1] = s * 0.95f;
        }

        using var writer = new WaveFileWriter(path, WaveFormat.CreateIeeeFloatWaveFormat(Sr, 2));
        writer.WriteSamples(data, 0, data.Length);
    }

    private static void WriteMeme(string path, double seconds, double freq)
    {
        var frames = (int)(seconds * Sr);
        var data = new float[frames * 2];

        for (int i = 0; i < frames; i++)
        {
            double t = (double)i / Sr;
            double env = Math.Min(1, t / 0.02) * Math.Exp(-t * 1.5);
            double s = Math.Sin(2 * Math.PI * freq * t) * 0.5 * env;
            data[i * 2] = (float)s;
            data[i * 2 + 1] = (float)s;
        }

        using var writer = new WaveFileWriter(path, WaveFormat.CreateIeeeFloatWaveFormat(Sr, 2));
        writer.WriteSamples(data, 0, data.Length);
    }
}
