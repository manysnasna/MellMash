using System;
using System.Collections.Generic;
using System.Linq;
using MellMash.Core.Mixing;
using MellMash.Core.Model;
using NAudio.Wave;

namespace MellMash.Audio.Playback;

public sealed class MixEngine : ISampleProvider
{
    private readonly Project _project;
    private readonly Dictionary<Guid, (Clip Clip, IAudioSource Source)> _active = new();
    private readonly Func<Clip, IAudioSource?> _sourceFactory;
    private readonly Func<IAudioSource?>? _musicFactory;
    private readonly object _sync = new();
    private float[] _tempBuffer = new float[8192];
    private IAudioSource? _music;
    private string? _musicPath;

    public WaveFormat WaveFormat { get; }
    public long MasterPositionSamples { get; set; }

    public MixEngine(
        Project project,
        Func<Clip, IAudioSource?> sourceFactory,
        Func<IAudioSource?>? musicFactory = null)
    {
        _project = project;
        _sourceFactory = sourceFactory;
        _musicFactory = musicFactory;
        WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(project.SampleRate, 2);
    }

    public int Read(Span<float> buffer)
    {
        lock (_sync)
        {
            buffer.Clear();
            var sampleCount = buffer.Length;
            var frames = sampleCount / 2;

            MixMusic(buffer, frames);

            foreach (var clip in _project.Clips.ToList())
            {
                EnsureSource(clip);
                if (!_active.TryGetValue(clip.Id, out var entry)) continue;
                var source = entry.Source;

                if (MasterPositionSamples + frames <= clip.SlotStartSamples ||
                    MasterPositionSamples >= clip.SlotEndSamples)
                    continue;

                var localStart = Math.Max(0L, clip.SlotStartSamples - MasterPositionSamples);
                var sourceOffset = MasterPositionSamples + localStart - clip.SlotStartSamples;
                if (sourceOffset < 0 || sourceOffset >= source.LengthSamples) continue;

                source.PositionSamples = sourceOffset;

                var startIdx = (int)(localStart * 2);
                var remaining = sampleCount - startIdx;
                if (remaining <= 0) continue;

                var framesAvailable = (int)(clip.SlotEndSamples - (MasterPositionSamples + localStart));
                var framesToRead = Math.Min(remaining / 2, framesAvailable);
                var samplesToRead = framesToRead * 2;
                if (samplesToRead <= 0) continue;

                if (samplesToRead > _tempBuffer.Length)
                    _tempBuffer = new float[samplesToRead];

                var read = source.Read(_tempBuffer, 0, samplesToRead);
                var copyCount = Math.Min(read, sampleCount - startIdx);
                var dest = buffer.Slice(startIdx, copyCount);
                for (int i = 0; i < copyCount; i++)
                    dest[i] += _tempBuffer[i];
            }

            MasterPositionSamples += frames;
            return sampleCount;
        }
    }

    private void MixMusic(Span<float> buffer, int frames)
    {
        if (_project.MusicPath is null || _musicFactory is null) return;

        if (_music is null || !string.Equals(_musicPath, _project.MusicPath, StringComparison.OrdinalIgnoreCase))
        {
            _music?.Dispose();
            _music = null;
            _musicPath = null;
            try { _music = _musicFactory(); } catch { _music = null; }
            if (_music is null) return;
            _musicPath = _project.MusicPath;
        }

        var offset = _project.MusicOffsetSamples;
        var master = MasterPositionSamples;
        if (master + frames <= offset) return;

        var localStart = (int)Math.Max(0, offset - master);
        var sourceOffset = master + localStart - offset;
        var framesToRead = frames - localStart;
        if (framesToRead <= 0 || sourceOffset >= _music.LengthSamples) return;

        var samplesToRead = framesToRead * 2;
        if (samplesToRead > _tempBuffer.Length)
            _tempBuffer = new float[samplesToRead];

        _music.PositionSamples = sourceOffset;
        var read = _music.Read(_tempBuffer, 0, samplesToRead);
        var readFrames = read / 2;
        if (readFrames <= 0) return;

        var musicGain = (float)Math.Pow(10.0, _project.MusicGainDb / 20.0);
        var clips = _project.Clips;

        for (int i = 0; i < readFrames; i++)
        {
            var gain = musicGain * Ducking.GainAt(master + localStart + i, clips, _project.SampleRate);
            var dst = (localStart + i) * 2;
            buffer[dst] += _tempBuffer[i * 2] * gain;
            buffer[dst + 1] += _tempBuffer[i * 2 + 1] * gain;
        }
    }

    public void InvalidateMusic()
    {
        lock (_sync)
        {
            _music?.Dispose();
            _music = null;
            _musicPath = null;
        }
    }


    private void EnsureSource(Clip clip)
    {
        if (_active.ContainsKey(clip.Id)) return;
        try
        {
            var source = _sourceFactory(clip);
            if (source is not null)
                _active[clip.Id] = (clip, source);
        }
        catch
        {
        }
    }

    public void Invalidate(Clip clip)
    {
        lock (_sync)
        {
            if (_active.Remove(clip.Id, out var entry))
                entry.Source.Dispose();
        }
    }

    public void Clear()
    {
        lock (_sync)
        {
            foreach (var entry in _active.Values)
                entry.Source.Dispose();
            _active.Clear();
            _music?.Dispose();
            _music = null;
            _musicPath = null;
        }
    }
}