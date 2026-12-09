using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using MellMash.Core;
using MellMash.Core.Commands;
using MellMash.Core.Generation;
using MellMash.Core.Mixing;
using MellMash.Core.Model;
using MellMash.Core.Packs;
using Xunit;

namespace MellMash.Tests;

public class GenerationTests
{
    private static PackClip Clip(string id, int durationMs, int onsetMs = 0, params string[] tags) => new()
    {
        Id = id,
        File = $"audio/{id}.wav",
        Label = id,
        DurationMs = durationMs,
        OnsetMs = onsetMs,
        Tags = tags,
    };

    [Fact]
    public void Matcher_Picks_Closest_Duration()
    {
        var clips = new[] { Clip("long", 2000), Clip("close", 920), Clip("short", 300) };
        var match = MemeMatcher.Choose(38896, 44100, clips);
        Assert.NotNull(match);
        Assert.Equal("close", match!.Clip.Id);
        Assert.InRange(match.Speed, 0.95, 1.05);
    }

    [Fact]
    public void Matcher_Clamps_And_Trims_Long_Meme()
    {
        var match = MemeMatcher.Choose(10000, 44100, new[] { Clip("long", 2000) });
        Assert.NotNull(match);
        Assert.InRange(match!.Speed, 0.6, 1.6);
        Assert.True(match.SrcOutSamples - match.SrcInSamples <= 2 * 44100);
    }

    [Fact]
    public void Matcher_Skips_Leading_Onset()
    {
        var match = MemeMatcher.Choose(44100, 44100, new[] { Clip("one", 1040, onsetMs: 45) });
        Assert.NotNull(match);
        Assert.InRange(match!.SrcInSamples, 1900, 2100);
    }

    [Fact]
    public void Generator_Respects_Density_And_Creates_Editable_Clips()
    {
        var segments = Enumerable.Range(0, 10)
            .Select(i => new TrackSegment(i * 44100L, (i + 1) * 44100L))
            .ToArray();
        var pack = new[] { Clip("a", 920, 0, "phrase"), Clip("b", 700, 0, "phrase") };

        var clips = MashupGenerator.Generate(segments, pack, 44100,
            new GenerationOptions { Density = 0.5, Seed = 3 });

        Assert.Equal(5, clips.Count);
        Assert.All(clips, c =>
        {
            Assert.InRange(c.Speed, MemeMatcher.MinSpeed, MemeMatcher.MaxSpeed);
            Assert.Equal(-10.0, c.DuckDb);
            Assert.True(c.SlotEndSamples > c.SlotStartSamples);
        });
    }

    [Fact]
    public void Generator_Repeats_Short_Meme_Without_Overlap()
    {
        var segments = new[] { new TrackSegment(0, 3 * 44100L) };
        var pack = new[] { Clip("tiny", 300, 0, "phrase") };

        var clips = MashupGenerator.Generate(segments, pack, 44100,
            new GenerationOptions { Density = 1.0, Seed = 1 });

        Assert.True(clips.Count > 1);
        Assert.All(clips, c => Assert.Equal("tiny", c.MemeId));
        Assert.Equal(0, clips[0].SlotStartSamples);

        for (int i = 1; i < clips.Count; i++)
            Assert.True(
                clips[i].SlotStartSamples >= clips[i - 1].SlotEndSamples,
                $"clip {i} overlaps the previous one");

        Assert.InRange(clips[^1].SlotEndSamples, 3 * 44100L - 100, 3 * 44100L);
        Assert.All(clips, c => Assert.InRange(c.Speed, MemeMatcher.MinSpeed, MemeMatcher.MaxSpeed));
    }

    [Fact]
    public void Ducking_Envelope_Attacks_Holds_Releases()
    {
        var clip = new Clip
        {
            SlotStartSamples = 44100,
            SlotEndSamples = 88200,
            DuckDb = -10,
        };
        var clips = new[] { clip };
        const int sr = 44100;

        var expected = (float)Math.Pow(10, -10.0 / 20.0);
        Assert.Equal(1.0f, Ducking.GainAt(44000, clips, sr), 3);
        Assert.Equal(expected, Ducking.GainAt(66150, clips, sr), 3);
        Assert.True(Ducking.GainAt(88300, clips, sr) < expected + 0.05f);
        Assert.Equal(1.0f, Ducking.GainAt(88200 + 44100 / 5, clips, sr), 3);
    }

    [Fact]
    public void Undo_Capacity_Keeps_Newest_Commands()
    {
        var project = new Project();
        var stack = new UndoStack(project, capacity: 3);
        for (int i = 0; i < 10; i++)
            stack.Do(new AddClipCommand(new Clip { MemeId = i.ToString() }));

        stack.Undo();
        stack.Undo();
        stack.Undo();

        Assert.Equal(7, project.Clips.Count);
    }

    [Fact]
    public void Serialization_Saves_To_New_Path()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"MellMashSave_{Guid.NewGuid():N}");
        var path = Path.Combine(dir, "new.mellproj");
        try
        {
            ProjectSerialization.Save(new Project { Name = "fresh" }, path);
            Assert.True(File.Exists(path));
            Assert.Equal("fresh", ProjectSerialization.Load(path).Name);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }
}

public class PackTests
{
    [Fact]
    public void Import_Zip_Loads_Manifest_And_Finds_Audio()
    {
        var work = Path.Combine(Path.GetTempPath(), $"MellMashPack_{Guid.NewGuid():N}");
        var source = Path.Combine(work, "src");
        var zip = Path.Combine(work, "pack.zip");
        var dest = Path.Combine(work, "imported");
        try
        {
            Directory.CreateDirectory(Path.Combine(source, "audio"));
            File.WriteAllBytes(Path.Combine(source, "audio", "001.wav"), [1, 2, 3]);
            File.WriteAllText(Path.Combine(source, "manifest.json"), """
            {
              "formatVersion": 1,
              "name": "Test Pack",
              "version": 2,
              "author": "tests",
              "sampleRate": 44100,
              "clips": [
                { "id": "001", "file": "audio/001.wav", "label": "баба чай",
                  "tags": ["phrase"], "durationMs": 920, "onsetMs": 45 }
              ]
            }
            """);

            ZipFile.CreateFromDirectory(source, zip);
            var pack = PackLibrary.ImportZip(zip, dest);

            Assert.Equal("Test Pack", pack.Manifest.Name);
            Assert.Equal(2, pack.Manifest.Version);
            Assert.Single(pack.Clips);
            Assert.Equal("баба чай", pack.Search("баба").Single().Label);
            Assert.True(File.Exists(pack.GetAudioPath("001")));
        }
        finally
        {
            if (Directory.Exists(work)) Directory.Delete(work, true);
        }
    }

    [Fact]
    public void Import_Zip_Rejects_Path_Traversal()
    {
        var work = Path.Combine(Path.GetTempPath(), $"MellMashPack_{Guid.NewGuid():N}");
        var zip = Path.Combine(work, "evil.zip");
        var dest = Path.Combine(work, "out");
        try
        {
            Directory.CreateDirectory(work);
            using (var fs = File.Create(zip))
            using (var archive = new ZipArchive(fs, ZipArchiveMode.Create))
            {
                var entry = archive.CreateEntry("../evil.txt");
                using var writer = new StreamWriter(entry.Open());
                writer.Write("x");
            }

            Assert.ThrowsAny<Exception>(() => PackLibrary.ImportZip(zip, dest));
            Assert.False(File.Exists(Path.Combine(work, "evil.txt")));
        }
        finally
        {
            if (Directory.Exists(work)) Directory.Delete(work, true);
        }
    }
}
