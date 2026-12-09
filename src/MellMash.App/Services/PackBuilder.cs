using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using MellMash.Audio.Analysis;
using MellMash.Audio.Waveform;
using MellMash.Core.Packs;
using MellMash.Dsp.Cli;
using NAudio.Wave;

namespace MellMash.App.Services;

/// <summary>Builds a <c>.mellpack</c> zip from an arbitrary folder of audio files.</summary>
public static class PackBuilder
{
    private static readonly string[] Extensions =
        [".wav", ".mp3", ".flac", ".ogg", ".m4a", ".aac", ".opus"];

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
    };

    public static async Task<PackManifest> BuildAsync(
        string sourceFolder,
        string outputZip,
        string toolsDir,
        int sampleRate = 44100,
        IProgress<string>? status = null,
        CancellationToken ct = default)
    {
        var files = Directory.EnumerateFiles(sourceFolder, "*.*", SearchOption.AllDirectories)
            .Where(f => Extensions.Contains(Path.GetExtension(f).ToLowerInvariant()))
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (files.Length == 0)
            throw new InvalidOperationException("В папке нет аудиофайлов");

        var tempRoot = Path.Combine(Path.GetTempPath(), "MellMash", "packbuild-" + Guid.NewGuid().ToString("N"));
        var audioDir = Path.Combine(tempRoot, "audio");
        Directory.CreateDirectory(audioDir);

        var ffmpeg = new FfmpegRunner(toolsDir);
        var manifest = new PackManifest
        {
            Name = new DirectoryInfo(sourceFolder).Name,
            Version = 1,
            Author = "MellMash",
            SampleRate = sampleRate,
        };

        try
        {
            for (int i = 0; i < files.Length; i++)
            {
                ct.ThrowIfCancellationRequested();
                var file = files[i];
                status?.Report($"Обрабатываю {i + 1}/{files.Length}: {Path.GetFileName(file)}");

                var id = (i + 1).ToString("000");
                var decoded = Path.Combine(tempRoot, "decoded.wav");
                await ffmpeg.DecodeToFloat32WavAsync(file, decoded, sampleRate, ct);

                var samples = AudioLoader.ReadAllSamples(decoded);
                var frames = samples.Length / 2;
                if (frames == 0) continue;

                var (start, end) = FindContent(samples, sampleRate);
                var pad = sampleRate / 100; // 10 ms
                var onsetFrames = start > 0 ? pad : 0;
                var contentFrames = Math.Max(1, end - start);

                var outWav = Path.Combine(audioDir, id + ".wav");
                using (var writer = new WaveFileWriter(outWav, WaveFormat.CreateIeeeFloatWaveFormat(sampleRate, 2)))
                {
                    writer.WriteSamples(samples, (int)start * 2, (int)contentFrames * 2);
                }

                var label = Path.GetFileNameWithoutExtension(file).Replace('_', ' ').Trim();
                manifest.Clips.Add(new PackClip
                {
                    Id = id,
                    File = $"audio/{id}.wav",
                    Label = string.IsNullOrWhiteSpace(label) ? id : label,
                    Tags = ["phrase"],
                    DurationMs = (int)Math.Round(contentFrames * 1000.0 / sampleRate),
                    OnsetMs = (int)Math.Round(onsetFrames * 1000.0 / sampleRate),
                    Lufs = -16.0,
                });

                try { File.Delete(decoded); } catch { }
            }

            if (manifest.Clips.Count == 0)
                throw new InvalidOperationException("Не удалось обработать ни один файл");

            File.WriteAllText(
                Path.Combine(tempRoot, PackLibrary.ManifestFileName),
                JsonSerializer.Serialize(manifest, JsonOptions));

            if (File.Exists(outputZip)) File.Delete(outputZip);
            ZipFile.CreateFromDirectory(tempRoot, outputZip, CompressionLevel.Optimal, false);

            status?.Report($"Готово: {manifest.Clips.Count} звуков");
            return manifest;
        }
        finally
        {
            try { if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, true); } catch { }
        }
    }

    private static (long start, long end) FindContent(float[] stereo, int sampleRate)
    {
        var frames = stereo.Length / 2;
        var threshold = 0.004f; // ~ -48 dBFS
        const int block = 256;

        long first = -1, last = -1;
        for (int b = 0; b < frames; b += block)
        {
            int to = Math.Min(frames, b + block);
            float peak = 0;
            for (int f = b; f < to; f++)
            {
                var a = Math.Abs(stereo[f * 2]);
                var c = Math.Abs(stereo[f * 2 + 1]);
                if (a > peak) peak = a;
                if (c > peak) peak = c;
            }

            if (peak >= threshold)
            {
                if (first < 0) first = b;
                last = to - 1;
            }
        }

        if (first < 0) return (0, frames);

        var pad = sampleRate / 100; // 10 ms
        first = Math.Max(0, first - pad);
        last = Math.Min(frames - 1, last + pad);
        return (first, last + 1);
    }
}
