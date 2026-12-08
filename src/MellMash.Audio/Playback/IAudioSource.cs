namespace MellMash.Audio.Playback;

public interface IAudioSource : IDisposable
{
    int SampleRate { get; }
    int Channels { get; }
    long PositionSamples { get; set; }
    long LengthSamples { get; }

    int Read(float[] buffer, int offset, int count);
}