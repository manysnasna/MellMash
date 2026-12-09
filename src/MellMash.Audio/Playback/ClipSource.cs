using System;
using System.IO;
using MellMash.Core.Model;
using NAudio.Wave;

namespace MellMash.Audio.Playback;

public sealed class ClipSource : IAudioSource
{
    private readonly AudioFileReader? _reader;
    private readonly float _gainLinear;
    public int SampleRate { get; } = 44100;
    public int Channels { get; } = 2;
    public long LengthSamples { get; }

    public long PositionSamples
    {
        get => _reader?.CurrentTime.TotalSeconds > 0
            ? (long)(_reader.CurrentTime.TotalSeconds * SampleRate)
            : 0;
        set
        {
            if (_reader is not null && value >= 0 && value < LengthSamples)
                _reader.CurrentTime = TimeSpan.FromSeconds((double)value / SampleRate);
        }
    }

    public ClipSource(string renderedWavPath, double gainDb)
    {
        if (!File.Exists(renderedWavPath))
            throw new FileNotFoundException(renderedWavPath);

        _reader = new AudioFileReader(renderedWavPath);
        _gainLinear = (float)Math.Pow(10.0, gainDb / 20.0);

        if (_reader.WaveFormat.SampleRate != SampleRate || _reader.WaveFormat.Channels != Channels)
            throw new InvalidOperationException(
                $"Render must be {SampleRate}Hz stereo, got {_reader.WaveFormat}");

        LengthSamples = _reader.Length / (_reader.WaveFormat.BitsPerSample / 8) / Channels;
    }

    public int Read(float[] buffer, int offset, int count)
    {
        if (_reader is null) return 0;
        var span = new Span<float>(buffer, offset, count);
        var n = _reader.Read(span);
        for (int i = 0; i < n; i++)
            span[i] *= _gainLinear;
        return n;
    }

    public void Dispose() => _reader?.Dispose();
}