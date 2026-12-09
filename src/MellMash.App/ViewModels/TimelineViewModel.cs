using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using MellMash.Audio.Analysis;
using MellMash.Audio.Waveform;
using MellMash.Core.Model;

namespace MellMash.App.ViewModels;

public partial class TimelineViewModel : ObservableObject
{
    [ObservableProperty] private double _pixelsPerSecond = 100.0;
    [ObservableProperty] private double _scrollOffset = 0.0;
    [ObservableProperty] private long _playbackPositionSamples = 0;
    [ObservableProperty] private WaveformPeaks? _waveform;
    [ObservableProperty] private long _durationSamples = 0;
    [ObservableProperty] private Guid? _selectedClipId;
    [ObservableProperty] private double _bpm = 120.0;

    public Project Project { get; }

    public Func<string, string>? MemeLabelResolver { get; set; }

    public const double MinPixelsPerSecond = 10.0;
    public const double MaxPixelsPerSecond = 2000.0;

    public event Action<Clip?>? ClipSelected;
    public event Action<Clip, Clip>? ClipEdited;
    public event Action<long>? PlayheadSeeked;

    public TimelineViewModel(Project project)
    {
        Project = project;
        Bpm = project.Bpm;
    }

    public void SetWaveform(WaveformPeaks? peaks, long durationSamples)
    {
        Waveform = peaks;
        DurationSamples = durationSamples;
    }

    public void NotifyClipsChanged()
    {
        Bpm = Project.Bpm;
        OnPropertyChanged(nameof(Clips));
        OnPropertyChanged(nameof(ClipCount));
        if (SelectedClipId is { } id && Project.FindClip(id) is null)
            SelectedClipId = null;
    }

    public int ClipCount => Project.Clips.Count;

    public void Zoom(double factor, double cursorX)
    {
        var oldPps = PixelsPerSecond;
        var newPps = Math.Clamp(oldPps * factor, MinPixelsPerSecond, MaxPixelsPerSecond);

        var timeAtCursor = (ScrollOffset + cursorX) / oldPps;
        PixelsPerSecond = newPps;
        ScrollOffset = Math.Max(0, timeAtCursor * newPps - cursorX);
    }

    public void Pan(double deltaX)
    {
        ScrollOffset = Math.Max(0, ScrollOffset + deltaX);
    }

    public double SampleToX(long sample)
    {
        var seconds = (double)sample / Project.SampleRate;
        return seconds * PixelsPerSecond - ScrollOffset;
    }

    public long XToSample(double x)
    {
        var seconds = (x + ScrollOffset) / PixelsPerSecond;
        return (long)(seconds * Project.SampleRate);
    }

    public long Snap(long sample, bool enabled)
    {
        if (!enabled) return Math.Max(0, sample);
        var grid = TempoEstimator.EighthNoteSamples(Bpm <= 1 ? 120 : Bpm, Project.SampleRate);
        var snapped = (long)Math.Round((double)sample / grid) * grid;
        return Math.Max(0, snapped);
    }

    public Clip? HitTest(double x, double y)
    {
        // Clips are drawn in the middle band; ignore ruler area.
        if (y < 24) return null;

        for (int i = Project.Clips.Count - 1; i >= 0; i--)
        {
            var clip = Project.Clips[i];
            var left = SampleToX(clip.SlotStartSamples);
            var right = SampleToX(clip.SlotEndSamples);
            if (x >= left - 2 && x <= right + 2)
                return clip;
        }
        return null;
    }

    public void Select(Clip? clip)
    {
        SelectedClipId = clip?.Id;
        ClipSelected?.Invoke(clip);
    }

    public void CommitEdit(Clip before, Clip after)
    {
        ClipEdited?.Invoke(before, after);
    }

    public void Seek(long sample)
    {
        sample = Math.Max(0, sample);
        PlaybackPositionSamples = sample;
        PlayheadSeeked?.Invoke(sample);
    }

    public IReadOnlyList<Clip> Clips => Project.Clips;
}
