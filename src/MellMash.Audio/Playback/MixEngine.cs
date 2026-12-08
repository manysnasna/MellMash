using System;
using System.Collections.Generic;
using System.Linq;
using MellMash.Core.Model;
using NAudio.Wave;

namespace MellMash.Audio.Playback;

public sealed class MixEngine : ISampleProvider
{
    private readonly Project _project;
    private readonly Dictionary<Guid, (Clip Clip, IAudioSource Source)> _active = new();
    private readonly Func<Clip, IAudioSource?> _sourceFactory;
    private readonly object _sync = new();
    private float[] _tempBuffer = new float[8192];

    public WaveFormat WaveFormat { get; }
    public long MasterPositionSamples { get; set; }

    public MixEngine(Project project, Func<Clip, IAudioSource?> sourceFactory)
    {
        _project = project;
        _sourceFactory = sourceFactory;
        WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(project.SampleRate, 2);
    }

    public int Read(Span<float> buffer)
    {
        lock (_sync)
        {
            buffer.Clear();
            var sampleCount = buffer.Length;

            foreach (var clip in _project.Clips.ToList())
            {
                EnsureSource(clip);
                if (!_active.TryGetValue(clip.Id, out var entry)) continue;
                var source = entry.Source;

                if (MasterPositionSamples + sampleCount / 2 <= clip.SlotStartSamples ||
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

            MasterPositionSamples += sampleCount / 2;
            return sampleCount;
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
        }
    }
}