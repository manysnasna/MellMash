using System;
using System.IO;
using NAudio.Wave;

namespace MellMash.Audio.Playback;

/// <summary>Plays a decoded 44.1 kHz stereo WAV (used for the background song).</summary>
public sealed class FileAudioSource : IAudioSource
{
    private readonly AudioFileReader _reader;
    private readonly float _gainLinear;

    public int SampleRate { get; }
    public int Channels { get; }
    public long LengthSamples { get; }

    public long PositionSamples
    {
        get => (long)(_reader.CurrentTime.TotalSeconds * SampleRate);
        set
        {
            if (value < 0) value = 0;
            if (value > LengthSamples) value = LengthSamples;
            _reader.CurrentTime = TimeSpan.FromSeconds((double)value / SampleRate);
        }
    }

    public FileAudioSource(string wavPath, int sampleRate = 44100, int channels = 2, double gainDb = 0)
    {
        if (!File.Exists(wavPath))
            throw new FileNotFoundException(wavPath);

        _reader = new AudioFileReader(wavPath);
        if (_reader.WaveFormat.SampleRate != sampleRate || _reader.WaveFormat.Channels != channels)
        {
            _reader.Dispose();
            throw new InvalidOperationException(
                $"Source must be {sampleRate} Hz {channels}ch, got {_reader.WaveFormat}");
        }

        SampleRate = sampleRate;
        Channels = channels;
        _gainLinear = (float)Math.Pow(10.0, gainDb / 20.0);
        LengthSamples = _reader.Length / (_reader.WaveFormat.BitsPerSample / 8) / channels;
    }

    public int Read(float[] buffer, int offset, int count)
    {
        var span = new Span<float>(buffer, offset, count);
        var n = _reader.Read(span);
        if (_gainLinear != 1.0f)
        {
            for (int i = 0; i < n; i++) span[i] *= _gainLinear;
        }
        return n;
    }

    public void Dispose() => _reader.Dispose();
}
