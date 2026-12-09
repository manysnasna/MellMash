using System;
using System.Collections.Generic;

namespace MellMash.Core.Model;

public sealed class Project
{
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "Untitled";

    public int SampleRate { get; set; } = 44100;
    public double Bpm { get; set; } = 120.0;
    public string Key { get; set; } = "C";

    /// <summary>Path to the song the mashup is built on (decoded to 44.1 kHz stereo WAV).</summary>
    public string? MusicPath { get; set; }

    /// <summary>Offset of the song relative to timeline sample 0.</summary>
    public long MusicOffsetSamples { get; set; }

    /// <summary>Gain applied to the background song, before per-clip ducking.</summary>
    public double MusicGainDb { get; set; } = 0.0;

    public List<Clip> Clips { get; set; } = [];

    public double SamplesToSeconds(long samples) =>
        SampleRate > 0 ? (double)samples / SampleRate : 0;

    public long SecondsToSamples(double seconds) =>
        (long)Math.Round(seconds * SampleRate);

    public Clip? FindClip(Guid id) => Clips.Find(c => c.Id == id);
}