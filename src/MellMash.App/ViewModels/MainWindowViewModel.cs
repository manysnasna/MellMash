using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MellMash.App.Services;
using MellMash.Audio.Analysis;
using MellMash.Audio.Export;
using MellMash.Audio.Playback;
using MellMash.Audio.Waveform;
using MellMash.Core.Commands;
using MellMash.Core.Generation;
using MellMash.Core.Model;
using MellMash.Core.Packs;
using MellMash.Dsp.Media;
using MellMash.Dsp.Render;

namespace MellMash.App.ViewModels;

public partial class MainWindowViewModel : ObservableObject, IDisposable
{
    private readonly string _toolsDir;
    private readonly MusicLoader _musicLoader;
    private readonly RenderEngine _renderEngine;
    private readonly ConcurrentDictionary<Guid, string> _rendered = new();

    private PackLibrary? _pack;
    private string? _decodedMusicPath;
    private PlaybackEngine? _playback;
    private bool _suppressSeek;
    private bool _stopRequested;

    public Project Project { get; } = new();
    public UndoStack Undo { get; }
    public TimelineViewModel Timeline { get; }

    public ObservableCollection<PackClip> LibraryClips { get; } = [];

    [ObservableProperty] private string _status = "Готов";
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private double _progress;
    [ObservableProperty] private bool _hasPack;
    [ObservableProperty] private bool _hasMusic;
    [ObservableProperty] private string _packTitle = "Пак не установлен";
    [ObservableProperty] private string _packDetails = "Скачайте mellpack из закрепа Telegram";
    [ObservableProperty] private string _searchText = string.Empty;
    [ObservableProperty] private PackClip? _selectedLibraryClip;
    [ObservableProperty] private ClipEditorViewModel? _selectedClip;
    [ObservableProperty] private string _musicName = string.Empty;
    [ObservableProperty] private string _playbackPosition = "00:00.000";
    [ObservableProperty] private bool _isPlaying;
    [ObservableProperty] private double _density = 0.5;
    [ObservableProperty] private double _duckDb = -10;

    public string PlayButtonText => IsPlaying ? "⏸ Пауза" : "▶ Играть";
    public string PlayGlyph => IsPlaying ? "❚❚" : "▶";
    public string MusicDisplayName => string.IsNullOrWhiteSpace(MusicName) ? "NO TRACK LOADED" : MusicName;

    public bool NoPack => !HasPack;
    public bool HasSelection => SelectedClip is not null;
    public bool NoSelection => SelectedClip is null;

    public MainWindowViewModel()
    {
        _toolsDir = AppPaths.ToolsDirectory;
        _musicLoader = new MusicLoader(_toolsDir, Path.Combine(AppPaths.CacheDirectory, "music"));
        _renderEngine = new RenderEngine(
            _toolsDir,
            AppPaths.PacksDirectory,
            new RenderCache(Path.Combine(AppPaths.CacheDirectory, "render")),
            memePathResolver: id => _pack?.GetAudioPath(id),
            sampleRate: Project.SampleRate);

        Undo = new UndoStack(Project);
        Timeline = new TimelineViewModel(Project);
        Timeline.ClipSelected += SelectClip;
        Timeline.ClipEdited += OnTimelineClipEdited;
        Timeline.PlayheadSeeked += OnPlayheadSeeked;

        LoadPack(AppPaths.TryLoadOfficialPack());
    }

    partial void OnHasPackChanged(bool value) => OnPropertyChanged(nameof(NoPack));

    partial void OnSelectedClipChanged(ClipEditorViewModel? value)
    {
        OnPropertyChanged(nameof(HasSelection));
        OnPropertyChanged(nameof(NoSelection));
    }

    partial void OnIsPlayingChanged(bool value)
    {
        OnPropertyChanged(nameof(PlayButtonText));
        OnPropertyChanged(nameof(PlayGlyph));
    }

    partial void OnMusicNameChanged(string value) => OnPropertyChanged(nameof(MusicDisplayName));

    partial void OnSearchTextChanged(string value) => RefreshLibrary();

    private void LoadPack(PackLibrary? pack)
    {
        _pack = pack;
        HasPack = pack is not null;

        if (pack is null)
        {
            PackTitle = "Пак не установлен";
            PackDetails = "Скачайте mellpack-vN.zip из закрепа Telegram";
            LibraryClips.Clear();
            return;
        }

        PackTitle = $"{pack.Manifest.Name} v{pack.Manifest.Version}";
        PackDetails = $"{pack.Manifest.Clips.Count} {Plural(pack.Manifest.Clips.Count, "звук", "звука", "звуков")} · {pack.Manifest.Author}";
        Timeline.MemeLabelResolver = id => pack.Find(id)?.Label ?? id;
        RefreshLibrary();
    }

    private void RefreshLibrary()
    {
        LibraryClips.Clear();
        if (_pack is null) return;

        foreach (var clip in _pack.Search(SearchText))
            LibraryClips.Add(clip);
    }

    // ---------------------------------------------------------------- files

    private static IStorageProvider? Storage =>
        (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow?.StorageProvider;

    private static Window? MainWindow =>
        (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;

    [RelayCommand]
    private async Task LoadMusicAsync()
    {
        var provider = Storage;
        if (provider is null) return;

        var files = await provider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Выберите музыку",
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType("Аудио")
                {
                    Patterns = ["*.mp3", "*.wav", "*.flac", "*.ogg", "*.m4a", "*.aac", "*.opus"],
                },
            ],
        });

        if (files.Count > 0)
            await LoadMusicFromPathAsync(files[0].Path.LocalPath);
    }

    public async Task LoadMusicFromPathAsync(string path)
    {
        if (IsBusy) return;

        try
        {
            IsBusy = true;
            Progress = 0;
            Status = "Декодирую музыку…";

            StopPlayback();
            _decodedMusicPath = await _musicLoader.DecodeAsync(path);
            Project.Name = Path.GetFileNameWithoutExtension(path);
            MusicName = Path.GetFileName(path);
            HasMusic = true;

            Undo.Do(new SetMusicCommand(Project, _decodedMusicPath));

            Status = "Строю волну…";
            Progress = 50;
            var (peaks, frames) = await Task.Run(() =>
            {
                var samples = AudioLoader.ReadAllSamples(_decodedMusicPath);
                return (WaveformPeaks.Build(samples, 2), (long)(samples.Length / 2));
            });

            Timeline.SetWaveform(peaks, frames);
            Timeline.NotifyClipsChanged();
            Timeline.ScrollOffset = 0;
            Timeline.PlaybackPositionSamples = 0;
            PlaybackPosition = "00:00.000";
            _playback?.InvalidateMusic();
            Progress = 100;
            Status = HasPack
                ? $"«{MusicName}» загружена. Нажмите «Сгенерировать»."
                : $"«{MusicName}» загружена, но пак не установлен.";
        }
        catch (Exception ex)
        {
            Status = "Ошибка загрузки: " + ex.Message;
        }
        finally
        {
            IsBusy = false;
            Progress = 0;
        }
    }

    [RelayCommand]
    private async Task ImportPackAsync()
    {
        var provider = Storage;
        if (provider is null) return;

        var files = await provider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Импорт mellpack",
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType("MellPack") { Patterns = ["*.mellpack", "*.zip"] },
            ],
        });

        if (files.Count == 0) return;

        try
        {
            IsBusy = true;
            Status = "Импортирую пак…";
            await InstallPackFromPathAsync(files[0].Path.LocalPath);
        }
        catch (Exception ex)
        {
            Status = "Ошибка пака: " + ex.Message;
            IsBusy = false;
        }
    }

    public async Task InstallPackFromPathAsync(string zip)
    {
        try
        {
            IsBusy = true;
            Status = "Импортирую пак…";
            var pack = await Task.Run(() => AppPaths.InstallPackZip(zip));
            LoadPack(pack);
            Status = $"Пак установлен: {PackTitle}";
        }
        catch (Exception ex)
        {
            Status = "Ошибка пака: " + ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task BuildPackAsync()
    {
        var provider = Storage;
        if (provider is null) return;

        var folders = await provider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Папка со звуками для пака",
            AllowMultiple = false,
        });
        if (folders.Count == 0) return;

        var save = await provider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Сохранить mellpack",
            SuggestedFileName = "mellpack.zip",
            DefaultExtension = "zip",
            FileTypeChoices = [new FilePickerFileType("MellPack") { Patterns = ["*.zip"] }],
        });
        if (save is null) return;

        try
        {
            IsBusy = true;
            var folder = folders[0].Path.LocalPath;
            var output = save.Path.LocalPath;
            var progress = new Progress<string>(s => Status = s);

            var manifest = await PackBuilder.BuildAsync(folder, output, _toolsDir, Project.SampleRate, progress);
            var pack = await Task.Run(() => AppPaths.InstallPackZip(output));
            LoadPack(pack);
            Status = $"Пак собран: {manifest.Clips.Count} {Plural(manifest.Clips.Count, "звук", "звука", "звуков")}";
        }
        catch (Exception ex)
        {
            Status = "Ошибка сборки пака: " + ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private static void OpenTelegram()
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = AppPaths.TelegramUrl,
                UseShellExecute = true,
            });
        }
        catch
        {
        }
    }

    // ------------------------------------------------------------ generation

    [RelayCommand]
    private async Task GenerateAsync()
    {
        if (_pack is null || _decodedMusicPath is null || IsBusy) return;

        try
        {
            IsBusy = true;
            Progress = 0;
            Status = "Анализирую трек: бит, онсеты…";

            var analysis = await Task.Run(() =>
            {
                var samples = AudioLoader.ReadAllSamples(_decodedMusicPath);
                return TrackAnalyzer.Analyze(samples, Project.SampleRate);
            });

            Project.Bpm = analysis.Bpm;
            Timeline.Bpm = analysis.Bpm;
            Progress = 35;

            var options = new GenerationOptions
            {
                Density = Density,
                DuckDb = DuckDb,
                Seed = Environment.TickCount,
            };

            var generated = MashupGenerator.Generate(
                analysis.Segments, _pack.Clips, Project.SampleRate, options);

            if (generated.Count == 0)
            {
                Status = $"Нашёл {analysis.Segments.Count} мест, но ни один мем не подошёл.";
                return;
            }

            Undo.Do(new ReplaceClipsCommand(generated, Project.Clips.ToList(), "Generate mashup"));
            Timeline.NotifyClipsChanged();
            SelectClip(null);

            Status = $"BPM {analysis.Bpm:0.#} · {analysis.Segments.Count} {Plural(analysis.Segments.Count, "место", "места", "мест")} → {generated.Count} {Plural(generated.Count, "мем", "мема", "мемов")}. Рендерю…";
            Progress = 45;

            await EnsureRendersAsync(generated, 45, 100);

            Status = $"Готово: {generated.Count} {Plural(generated.Count, "мем", "мема", "мемов")}, BPM {analysis.Bpm:0.#}. Можно править на таймлайне.";
            Progress = 100;
        }
        catch (Exception ex)
        {
            Status = "Ошибка генерации: " + ex.Message;
        }
        finally
        {
            IsBusy = false;
            Progress = 0;
        }
    }

    private async Task EnsureRendersAsync(IEnumerable<Clip> clips, double from, double to)
    {
        var list = clips.ToList();
        for (int i = 0; i < list.Count; i++)
        {
            var clip = list[i];
            try
            {
                var path = await _renderEngine.RenderAsync(clip);
                _rendered[clip.Id] = path;
            }
            catch (Exception ex)
            {
                Status = $"Не смог отрендерить «{clip.MemeId}»: {ex.Message}";
            }

            Progress = from + (to - from) * (i + 1) / Math.Max(1, list.Count);
        }
    }

    private async Task RerenderClipAsync(Guid clipId)
    {
        var clip = Project.FindClip(clipId);
        if (clip is null) return;

        try
        {
            var path = await _renderEngine.RenderAsync(clip);
            _rendered[clip.Id] = path;
            _playback?.Invalidate(clip);
            Status = $"Клип обновлён: {clip.MemeId}";
        }
        catch (Exception ex)
        {
            Status = "Ошибка рендера: " + ex.Message;
        }
    }

    // --------------------------------------------------------------- editing

    private void SelectClip(Clip? clip)
    {
        SelectedClip?.Flush();

        if (clip is null)
        {
            SelectedClip = null;
            Timeline.SelectedClipId = null;
            return;
        }

        Timeline.SelectedClipId = clip.Id;
        SelectedClip = new ClipEditorViewModel(clip, _pack, Project.SampleRate, CommitClipEdit);
    }

    private void CommitClipEdit(Clip before, Clip after)
    {
        try
        {
            Undo.Do(new UpdateClipCommand(before.Id, before, after, "Edit clip"));
        }
        catch
        {
            return;
        }

        _ = RerenderClipAsync(after.Id);
    }

    private void OnTimelineClipEdited(Clip before, Clip after)
    {
        CommitClipEdit(before, after);
        if (SelectedClip?.Model.Id == after.Id)
            SelectedClip.RefreshTiming();
    }

    [RelayCommand]
    public void AddSelectedMeme()
    {
        if (SelectedLibraryClip is null || _pack is null) return;
        AddMeme(SelectedLibraryClip);
    }

    public void AddMeme(PackClip packClip)
    {
        var total = Math.Max(1, (long)Math.Round(packClip.DurationMs / 1000.0 * Project.SampleRate));
        var onset = (long)Math.Round(Math.Max(0, packClip.OnsetMs) / 1000.0 * Project.SampleRate);
        if (onset >= total) onset = 0;

        var start = Timeline.Snap(Timeline.PlaybackPositionSamples, true);
        var clip = new Clip
        {
            MemeId = packClip.Id,
            SlotStartSamples = start,
            SlotEndSamples = start + (total - onset),
            SrcInSamples = onset,
            SrcOutSamples = total,
            Speed = 1.0,
            DuckDb = DuckDb,
        };

        Undo.Do(new AddClipCommand(clip));
        Timeline.NotifyClipsChanged();
        SelectClip(clip);
        _ = RerenderClipAsync(clip.Id);
        Status = $"Добавлен «{packClip.Label}»";
    }

    [RelayCommand]
    private void DeleteSelected()
    {
        var clip = SelectedClip?.Model;
        if (clip is null) return;

        SelectedClip?.Flush();
        SelectClip(null);
        Undo.Do(new RemoveClipCommand(clip.Id));
        Timeline.NotifyClipsChanged();
        _rendered.TryRemove(clip.Id, out _);
        Status = "Клип удалён";
    }

    [RelayCommand]
    private void SplitAtPlayhead()
    {
        var clip = SelectedClip?.Model;
        var at = Timeline.PlaybackPositionSamples;

        if (clip is null || at <= clip.SlotStartSamples || at >= clip.SlotEndSamples)
        {
            clip = Project.Clips.FirstOrDefault(c =>
                at > c.SlotStartSamples && at < c.SlotEndSamples);
        }

        if (clip is null)
        {
            Status = "Поставьте плейхед внутрь клипа";
            return;
        }

        SelectedClip?.Flush();
        Undo.Do(new SplitClipCommand(Project, clip.Id, at));
        Timeline.NotifyClipsChanged();

        var left = Project.Clips.FirstOrDefault(c => c.SlotStartSamples < at && c.SlotEndSamples == at);
        SelectClip(left);
        foreach (var c in Project.Clips.Where(c => c.SlotStartSamples == at || (left is not null && c.Id == left.Id)))
            _ = RerenderClipAsync(c.Id);
        Status = "Клип разрезан";
    }

    [RelayCommand]
    private void UndoEdit()
    {
        SelectedClip?.Flush();
        Undo.Undo();
        AfterProjectChanged();
    }

    [RelayCommand]
    private void RedoEdit()
    {
        Undo.Redo();
        AfterProjectChanged();
    }

    private void AfterProjectChanged()
    {
        _playback?.Pause();
        IsPlaying = false;

        var selectedId = SelectedClip?.Model.Id;
        Timeline.NotifyClipsChanged();

        if (selectedId is { } id && Project.FindClip(id) is { } clip)
            SelectClip(clip);
        else
            SelectClip(null);

        _rendered.Clear();
        _playback?.ClearAll();
    }

    // -------------------------------------------------------------- playback

    [RelayCommand]
    private async Task PlayPauseAsync()
    {
        if (IsPlaying)
        {
            _playback?.Pause();
            IsPlaying = false;
            return;
        }

        if (_decodedMusicPath is null && Project.Clips.Count == 0)
            return;

        try
        {
            if (Project.Clips.Any(c => !_rendered.ContainsKey(c.Id)))
                await EnsureRendersAsync(Project.Clips, 0, 0);

            _playback ??= new PlaybackEngine(
                Project,
                clip => _rendered.TryGetValue(clip.Id, out var path)
                    ? new ClipSource(path, clip.GainDb)
                    : null,
                () => _decodedMusicPath is not null
                    ? new FileAudioSource(_decodedMusicPath, Project.SampleRate, 2)
                    : null);

            _playback.PositionChanged -= OnPositionChanged;
            _playback.PositionChanged += OnPositionChanged;

            var startAt = Timeline.PlaybackPositionSamples;
            if (Timeline.DurationSamples > 0 && startAt >= Timeline.DurationSamples)
                startAt = 0;

            _playback.SeekSamples(startAt);

            _stopRequested = false;
            _playback.Play();
            IsPlaying = true;
        }
        catch (Exception ex)
        {
            IsPlaying = false;
            Status = "Звук не запустился: " + ex.Message;
        }
    }

    [RelayCommand]
    private void Stop()
    {
        StopPlayback();
    }

    private void StopPlayback()
    {
        _stopRequested = true;
        _playback?.Stop();
        IsPlaying = false;
        Timeline.PlaybackPositionSamples = 0;
        PlaybackPosition = "00:00.000";
    }

    private void OnPlayheadSeeked(long sample)
    {
        if (_playback is null) return;
        _suppressSeek = true;
        _playback.SeekSamples(sample);
        _suppressSeek = false;
    }

    private void OnPositionChanged(long samples)
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (_suppressSeek) return;

            Timeline.PlaybackPositionSamples = samples;
            var seconds = (double)samples / Project.SampleRate;
            PlaybackPosition = $"{seconds / 60:00}:{seconds % 60:00.000}";

            if (!_stopRequested && Timeline.DurationSamples > 0 &&
                samples > Timeline.DurationSamples + Project.SampleRate)
            {
                _stopRequested = true;
                _playback?.Stop();
                IsPlaying = false;
            }
        });
    }

    // ---------------------------------------------------------------- export

    [RelayCommand]
    private async Task ExportAsync()
    {
        if (IsBusy) return;
        if (_decodedMusicPath is null && Project.Clips.Count == 0) return;

        var provider = Storage;
        if (provider is null) return;

        var save = await provider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Экспорт микса",
            SuggestedFileName = "mellmash.wav",
            DefaultExtension = "wav",
            FileTypeChoices = [new FilePickerFileType("WAV") { Patterns = ["*.wav"] }],
        });
        if (save is null) return;

        try
        {
            IsBusy = true;
            Status = "Рендерю клипы…";
            await EnsureRendersAsync(Project.Clips, 0, 30);

            SelectedClip?.Flush();
            var output = save.Path.LocalPath;
            var progress = new Progress<double>(p => Progress = p * 100);

            Status = "Собираю микс…";
            await Task.Run(() =>
                OfflineMixer.MixToWav(Project, _rendered, output, progress));

            Status = "Экспортировано: " + Path.GetFileName(output);
            Progress = 100;
        }
        catch (Exception ex)
        {
            Status = "Ошибка экспорта: " + ex.Message;
        }
        finally
        {
            IsBusy = false;
            Progress = 0;
        }
    }

    private static string Plural(int count, string one, string few, string many)
    {
        var n = Math.Abs(count);
        var n10 = n % 10;
        var n100 = n % 100;

        if (n10 == 1 && n100 != 11) return one;
        if (n10 is >= 2 and <= 4 && (n100 < 12 || n100 > 14)) return few;
        return many;
    }

    public void Dispose()
    {
        _playback?.Dispose();
        _renderEngine.Dispose();
    }
}
