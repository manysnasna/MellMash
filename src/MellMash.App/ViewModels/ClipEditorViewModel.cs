using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using MellMash.Core.Generation;
using MellMash.Core.Model;
using MellMash.Core.Packs;

namespace MellMash.App.ViewModels;

/// <summary>
/// Inspector for one clip. Edits mutate the model immediately and are
/// committed to the undo stack after a short debounce, so dragging a slider
/// produces one undo step instead of fifty.
/// </summary>
public partial class ClipEditorViewModel : ObservableObject
{
    private readonly PackLibrary? _pack;
    private readonly Action<Clip, Clip> _commit;
    private readonly DispatcherTimer _timer;
    private Clip? _pendingBefore;
    private bool _suppress;

    public Clip Model { get; }
    public int SampleRate { get; }

    public IReadOnlyList<PackClip> AvailableMemes { get; }

    [ObservableProperty] private PackClip? _selectedMeme;
    [ObservableProperty] private double _speed = 1;
    [ObservableProperty] private double _gainDb;
    [ObservableProperty] private double _pitch;
    [ObservableProperty] private double _formant;
    [ObservableProperty] private double _duckDb = -10;

    public string MemeName => SelectedMeme?.Label ?? Model.MemeId;
    public string SlotText =>
        $"{Time(Model.SlotStartSamples)} – {Time(Model.SlotEndSamples)}  ({Seconds(Model.SlotDurationSamples):0.00} с)";
    public string SourceText =>
        $"{Seconds(Model.SrcInSamples):0.000} – {Seconds(Model.SrcOutSamples):0.000} с";

    public ClipEditorViewModel(Clip clip, PackLibrary? pack, int sampleRate, Action<Clip, Clip> commit)
    {
        Model = clip;
        _pack = pack;
        SampleRate = sampleRate;
        _commit = commit;
        AvailableMemes = pack?.Clips.ToArray() ?? [];

        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) };
        _timer.Tick += (_, _) => Flush();

        Reload();
    }

    public void Reload()
    {
        _suppress = true;
        Speed = Model.Speed;
        GainDb = Model.GainDb;
        Pitch = Model.Pitch;
        Formant = Model.Formant;
        DuckDb = Model.DuckDb;
        SelectedMeme = _pack?.Find(Model.MemeId);
        _suppress = false;

        OnPropertyChanged(nameof(MemeName));
        OnPropertyChanged(nameof(SlotText));
        OnPropertyChanged(nameof(SourceText));
    }

    public void Flush()
    {
        _timer.Stop();
        if (_pendingBefore is null) return;
        var before = _pendingBefore;
        _pendingBefore = null;
        _commit(before, Model.Clone());
    }

    public void RefreshTiming()
    {
        OnPropertyChanged(nameof(SlotText));
        OnPropertyChanged(nameof(SourceText));
    }

    private void BeforeEdit()
    {
        if (_suppress) return;
        _pendingBefore ??= Model.Clone();
        _timer.Stop();
        _timer.Start();
    }

    partial void OnSpeedChanged(double value)
    {
        if (_suppress) return;
        BeforeEdit();
        Model.Speed = Math.Clamp(value, 0.25, 4.0);
    }

    partial void OnGainDbChanged(double value)
    {
        if (_suppress) return;
        BeforeEdit();
        Model.GainDb = value;
    }

    partial void OnPitchChanged(double value)
    {
        if (_suppress) return;
        BeforeEdit();
        Model.Pitch = value;
    }

    partial void OnFormantChanged(double value)
    {
        if (_suppress) return;
        BeforeEdit();
        Model.Formant = value;
    }

    partial void OnDuckDbChanged(double value)
    {
        if (_suppress) return;
        BeforeEdit();
        Model.DuckDb = value;
    }

    partial void OnSelectedMemeChanged(PackClip? value)
    {
        if (_suppress || value is null) return;

        BeforeEdit();
        Model.MemeId = value.Id;

        var total = (long)Math.Round(value.DurationMs / 1000.0 * SampleRate);
        var onset = (long)Math.Round(Math.Max(0, value.OnsetMs) / 1000.0 * SampleRate);
        if (onset >= total) onset = 0;
        var usable = Math.Max(1, total - onset);
        var slot = Math.Max(1, Model.SlotDurationSamples);

        var natural = (double)usable / slot;
        var speed = Math.Clamp(natural, MemeMatcher.MinSpeed, MemeMatcher.MaxSpeed);
        var used = Math.Min(usable, (long)Math.Round(slot * speed));

        Model.SrcInSamples = onset;
        Model.SrcOutSamples = onset + Math.Max(1, used);
        Model.Speed = speed;

        _suppress = true;
        Speed = speed;
        _suppress = false;

        OnPropertyChanged(nameof(MemeName));
        OnPropertyChanged(nameof(SourceText));
    }

    private string Time(long samples)
    {
        var s = (double)samples / SampleRate;
        return $"{s / 60:0}:{s % 60:00.0}";
    }

    private double Seconds(long samples) => (double)samples / SampleRate;
}
