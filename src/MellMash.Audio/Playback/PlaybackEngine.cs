using System;
using System.Runtime.Versioning;
using System.Threading;
using MellMash.Core.Model;
using NAudio.Wave;

#pragma warning disable CS0618

namespace MellMash.Audio.Playback;

[SupportedOSPlatform("windows")]
public sealed class PlaybackEngine : IDisposable
{
    private readonly MixEngine _mixer;
    private readonly WasapiOut _output;
    private CancellationTokenSource? _positionCts;

    public event Action<long>? PositionChanged;
    public event Action? PlaybackStopped;

    public bool IsPlaying { get; private set; }
    public long PositionSamples
    {
        get => _mixer.MasterPositionSamples;
        set => _mixer.MasterPositionSamples = Math.Max(0, value);
    }

    public PlaybackEngine(
        Project project,
        Func<Clip, IAudioSource?> sourceFactory,
        Func<IAudioSource?>? musicFactory = null)
    {
        _mixer = new MixEngine(project, sourceFactory, musicFactory);
        _output = new WasapiOut();
        _output.Init(_mixer);
        _output.PlaybackStopped += (_, _) =>
        {
            IsPlaying = false;
            PlaybackStopped?.Invoke();
        };
    }

    public void Play()
    {
        if (IsPlaying) return;
        _output.Play();
        IsPlaying = true;
        StartPositionTimer();
    }

    public void Pause()
    {
        if (!IsPlaying) return;
        _output.Pause();
        IsPlaying = false;
        StopPositionTimer();
    }

    public void Stop()
    {
        _output.Stop();
        PositionSamples = 0;
        IsPlaying = false;
        StopPositionTimer();
        PositionChanged?.Invoke(0);
    }

    public void SeekSamples(long samples)
    {
        PositionSamples = samples;
        PositionChanged?.Invoke(PositionSamples);
    }

    public void SeekSeconds(double seconds, int sampleRate)
    {
        SeekSamples((long)(seconds * sampleRate));
    }

    public void Invalidate(Clip clip) => _mixer.Invalidate(clip);
    public void InvalidateMusic() => _mixer.InvalidateMusic();
    public void ClearAll() => _mixer.Clear();

    private void StartPositionTimer()
    {
        _positionCts = new CancellationTokenSource();
        var token = _positionCts.Token;
        var thread = new Thread(() =>
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    PositionChanged?.Invoke(PositionSamples);
                    Thread.Sleep(33);
                }
                catch { }
            }
        })
        { IsBackground = true };
        thread.Start();
    }

    private void StopPositionTimer()
    {
        _positionCts?.Cancel();
        _positionCts?.Dispose();
        _positionCts = null;
    }

    public void Dispose()
    {
        Stop();
        _mixer.Clear();
        _output.Dispose();
    }
}