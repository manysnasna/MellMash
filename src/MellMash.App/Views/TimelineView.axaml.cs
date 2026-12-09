using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using MellMash.App.ViewModels;
using MellMash.Audio.Analysis;
using MellMash.Core.Model;
using SkiaSharp;

namespace MellMash.App.Views;

public partial class TimelineView : UserControl
{
    private const double RulerHeight = 26;
    private const double EdgeGrabPx = 6;

    private TimelineViewModel? _vm;
    private bool _isPanning;
    private Point _lastPanPoint;
    private bool _isScrubbing;

    private Clip? _dragClip;
    private Clip? _dragBefore;
    private DragMode _dragMode;
    private double _dragStartX;
    private long _dragOriginalStart;
    private long _dragOriginalEnd;
    private bool _dragChanged;

    private enum DragMode { None, Move, ResizeLeft, ResizeRight }

    public TimelineView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (_vm is not null)
            _vm.PropertyChanged -= OnViewModelPropertyChanged;

        _vm = DataContext as TimelineViewModel;

        if (_vm is not null)
            _vm.PropertyChanged += OnViewModelPropertyChanged;

        InvalidateVisual();
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(TimelineViewModel.Waveform)
            or nameof(TimelineViewModel.PixelsPerSecond)
            or nameof(TimelineViewModel.ScrollOffset)
            or nameof(TimelineViewModel.PlaybackPositionSamples)
            or nameof(TimelineViewModel.SelectedClipId)
            or nameof(TimelineViewModel.Clips)
            or nameof(TimelineViewModel.Bpm))
        {
            InvalidateVisual();
        }
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);

        var width = Math.Max(1, (int)Math.Ceiling(Bounds.Width));
        var height = Math.Max(1, (int)Math.Ceiling(Bounds.Height));

        using var bitmap = new SKBitmap(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(new SKColor(0x14, 0x16, 0x19));

        if (_vm is not null)
        {
            DrawRuler(canvas, width);
            DrawGrid(canvas, width, height);
            DrawWaveform(canvas, width, height);
            DrawClips(canvas, width, height);
            DrawPlayhead(canvas, height);
        }
        else
        {
            using var paint = new SKPaint { Color = new SKColor(130, 136, 150) };
            using var font = new SKFont(SKTypeface.FromFamilyName("Segoe UI"), 14);
            canvas.DrawText("Нет проекта", 16, 28, SKTextAlign.Left, font, paint);
        }

        using var image = new WriteableBitmap(
            new PixelSize(width, height),
            new Vector(96, 96),
            PixelFormat.Bgra8888,
            AlphaFormat.Premul);

        using (var locked = image.Lock())
        {
            var src = bitmap.GetPixels();
            var dst = locked.Address;
            var copyBytes = Math.Min(bitmap.RowBytes, locked.RowBytes);
            var buffer = new byte[copyBytes];

            for (var y = 0; y < height; y++)
            {
                Marshal.Copy(src + y * bitmap.RowBytes, buffer, 0, copyBytes);
                Marshal.Copy(buffer, 0, dst + y * locked.RowBytes, copyBytes);
            }
        }

        context.DrawImage(image, new Rect(0, 0, width, height));
    }

    private void DrawRuler(SKCanvas canvas, double width)
    {
        using var bg = new SKPaint { Color = new SKColor(0x1B, 0x1E, 0x23) };
        canvas.DrawRect(0, 0, (float)width, (float)RulerHeight, bg);
        using var edge = new SKPaint { Color = new SKColor(0x2E, 0x33, 0x3D), StrokeWidth = 1 };
        canvas.DrawLine(0, (float)RulerHeight - 0.5f, (float)width, (float)RulerHeight - 0.5f, edge);

        if (_vm is null) return;
        var pps = _vm.PixelsPerSecond;
        var stepSeconds = pps >= 140 ? 1.0 : pps >= 60 ? 2.0 : pps >= 25 ? 5.0 : 15.0;
        var startSeconds = _vm.ScrollOffset / pps;
        var first = Math.Floor(startSeconds / stepSeconds) * stepSeconds;

        using var tick = new SKPaint { Color = new SKColor(0x55, 0x5E, 0x6C), StrokeWidth = 1 };
        using var text = new SKPaint { Color = new SKColor(0x98, 0xA1, 0xAD) };
        using var font = new SKFont(SKTypeface.FromFamilyName("Cascadia Mono"), 9);

        for (var t = first; ; t += stepSeconds)
        {
            var x = t * pps - _vm.ScrollOffset;
            if (x > width) break;
            if (x < -2) continue;

            canvas.DrawLine((float)x, (float)RulerHeight - 6, (float)x, (float)RulerHeight, tick);
            var mins = (int)(t / 60);
            var secs = (int)(t % 60);
            canvas.DrawText($"{mins}:{secs:00}", (float)x + 3, 11, SKTextAlign.Left, font, text);
        }
    }

    private void DrawGrid(SKCanvas canvas, double width, double height)
    {
        if (_vm is null) return;
        var pps = _vm.PixelsPerSecond;
        var bpm = _vm.Bpm <= 1 ? 120 : _vm.Bpm;
        var eighth = TempoEstimator.EighthNoteSamples(bpm, _vm.Project.SampleRate);
        var eighthPx = eighth / (double)_vm.Project.SampleRate * pps;

        using var minor = new SKPaint { Color = new SKColor(0x1E, 0x22, 0x28), StrokeWidth = 1 };
        using var major = new SKPaint { Color = new SKColor(0x2A, 0x2F, 0x37), StrokeWidth = 1 };

        var step = eighthPx >= 4 ? eighth : eighth * 4;
        var startSample = _vm.XToSample(0);
        var start = (long)Math.Floor((double)startSample / step) * step;

        for (long s = start; ; s += step)
        {
            var x = _vm.SampleToX(s);
            if (x > width) break;
            if (x < 0) continue;

            var isMajor = s % (eighth * 4) == 0;
            canvas.DrawLine((float)x, (float)RulerHeight, (float)x, (float)height, isMajor ? major : minor);
        }
    }

    private void DrawWaveform(SKCanvas canvas, double width, double height)
    {
        var top = RulerHeight;
        var bottom = ClipLaneTop(height);

        // waveform lane plate
        using (var lane = new SKPaint { Color = new SKColor(0x17, 0x1A, 0x1E) })
            canvas.DrawRect(0, (float)top, (float)width, (float)(bottom - top), lane);

        using (var mid = new SKPaint { Color = new SKColor(0x22, 0x26, 0x2C), StrokeWidth = 1 })
            canvas.DrawLine(0, (float)((top + bottom) / 2), (float)width, (float)((top + bottom) / 2), mid);

        if (_vm?.Waveform is null) return;

        var peaks = _vm.Waveform;
        var sampleRate = _vm.Project.SampleRate;
        var pps = _vm.PixelsPerSecond;

        using var paint = new SKPaint
        {
            Color = new SKColor(0x63, 0xA8, 0x9F, 0xD2),
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 1,
        };

        var center = (top + bottom) / 2.0;
        var maxAmplitude = (bottom - top) / 2.0 * 0.86;

        var startSample = _vm.XToSample(0);
        var samplesPerPixel = (long)Math.Max(1, sampleRate / pps);

        for (var x = 0; x < width; x += 1)
        {
            var samplePos = startSample + (long)(x * samplesPerPixel);
            var (min, max) = peaks.GetRange(samplePos, samplePos + samplesPerPixel);

            var yMin = center - min * maxAmplitude;
            var yMax = center - max * maxAmplitude;
            canvas.DrawLine((float)x, (float)yMin, (float)x, (float)yMax, paint);
        }
    }

    private double ClipLaneTop(double height)
    {
        var top = RulerHeight + 8;
        return top + (height - top) * 0.52;
    }

    private void DrawClips(SKCanvas canvas, double width, double height)
    {
        if (_vm is null) return;

        var laneTop = ClipLaneTop(height);
        var laneBottom = height - 8;
        if (laneBottom <= laneTop) return;

        using (var lane = new SKPaint { Color = new SKColor(0x1A, 0x1D, 0x22) })
            canvas.DrawRect(0, (float)laneTop, (float)width, (float)(laneBottom - laneTop + 8), lane);
        using (var laneEdge = new SKPaint { Color = new SKColor(0x2E, 0x33, 0x3D), StrokeWidth = 1 })
            canvas.DrawLine(0, (float)laneTop, (float)width, (float)laneTop, laneEdge);

        using var fill = new SKPaint { Color = new SKColor(0x24, 0x36, 0x33), Style = SKPaintStyle.Fill };
        using var selectedFill = new SKPaint { Color = new SKColor(0x33, 0x50, 0x4A), Style = SKPaintStyle.Fill };
        using var border = new SKPaint
        {
            Color = new SKColor(0x3E, 0x6F, 0x69),
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 1,
        };
        using var selectedBorder = new SKPaint
        {
            Color = new SKColor(0x8A, 0xC9, 0xBE),
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 1,
        };
        using var accentBar = new SKPaint { Color = new SKColor(0x63, 0xA8, 0x9F) };
        using var text = new SKPaint { Color = new SKColor(0xD6, 0xDB, 0xE2) };
        using var subText = new SKPaint { Color = new SKColor(0x98, 0xA1, 0xAD) };
        using var font = new SKFont(SKTypeface.FromFamilyName("Inter"), 10);
        using var smallFont = new SKFont(SKTypeface.FromFamilyName("Cascadia Mono"), 9);

        foreach (var clip in _vm.Clips)
        {
            var x1 = _vm.SampleToX(clip.SlotStartSamples);
            var x2 = _vm.SampleToX(clip.SlotEndSamples);
            if (x2 < 0 || x1 > width) continue;
            if (x2 - x1 < 2) x2 = x1 + 2;

            var left = (float)Math.Max(-2, x1);
            var right = (float)Math.Min(width + 2, x2);
            var rect = new SKRect(left, (float)laneTop + 3, right, (float)laneBottom);
            var selected = clip.Id == _vm.SelectedClipId;

            canvas.DrawRoundRect(rect, 2, 2, selected ? selectedFill : fill);
            if (selected) canvas.DrawRoundRect(rect, 2, 2, selectedBorder);
            else canvas.DrawRoundRect(rect, 2, 2, border);

            // top state bar, FL-style clip stripe
            canvas.DrawRect(new SKRect(left + 1, rect.Top + 1, right - 1, rect.Top + 3), accentBar);

            if (right - left < 24) continue;

            var label = _vm.MemeLabelResolver?.Invoke(clip.MemeId) ?? clip.MemeId;
            if (label.Length > 26) label = label[..26] + "…";

            var save = canvas.Save();
            canvas.ClipRect(rect);
            canvas.DrawText(label, left + 5, (float)laneTop + 16, SKTextAlign.Left, font, text);
            canvas.DrawText($"×{clip.Speed:0.00}", left + 5, (float)laneTop + 29, SKTextAlign.Left, smallFont, subText);
            canvas.RestoreToCount(save);
        }
    }

    private void DrawPlayhead(SKCanvas canvas, double height)
    {
        if (_vm is null) return;

        var x = _vm.SampleToX(_vm.PlaybackPositionSamples);
        if (x < 0 || x > Bounds.Width) return;

        using var paint = new SKPaint
        {
            Color = new SKColor(0xC0, 0x66, 0x5C),
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 1,
        };

        canvas.DrawLine((float)x, 0, (float)x, (float)height, paint);

        using var head = new SKPaint { Color = new SKColor(0xC0, 0x66, 0x5C), Style = SKPaintStyle.Fill };
        using var builder = new SKPathBuilder();
        builder.MoveTo((float)x - 4, 0);
        builder.LineTo((float)x + 4, 0);
        builder.LineTo((float)x, 6);
        builder.Close();
        using var path = builder.Detach();
        canvas.DrawPath(path, head);
    }

    // ----------------------------------------------------------- interaction

    private void OnPointerWheelChanged(object? sender, PointerWheelEventArgs e)
    {
        if (_vm is null) return;

        if (e.KeyModifiers.HasFlag(KeyModifiers.Shift))
        {
            _vm.Pan(-e.Delta.Y * 80);
        }
        else
        {
            var factor = e.Delta.Y > 0 ? 1.2 : 0.8;
            _vm.Zoom(factor, e.GetPosition(this).X);
        }

        InvalidateVisual();
    }

    private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (_vm is null) return;
        var point = e.GetCurrentPoint(this);

        if (point.Properties.IsMiddleButtonPressed ||
            (point.Properties.IsLeftButtonPressed && e.KeyModifiers.HasFlag(KeyModifiers.Shift)))
        {
            _isPanning = true;
            _lastPanPoint = e.GetPosition(this);
            e.Pointer.Capture(this);
            return;
        }

        if (!point.Properties.IsLeftButtonPressed) return;

        var pos = e.GetPosition(this);
        var laneTop = ClipLaneTop(Bounds.Height);
        var clip = FindClipAt(pos.X, pos.Y, laneTop);

        if (clip is null)
        {
            _vm.Select(null);
            _isScrubbing = true;
            _vm.Seek(_vm.Snap(_vm.XToSample(pos.X), !e.KeyModifiers.HasFlag(KeyModifiers.Alt)));
            e.Pointer.Capture(this);
            InvalidateVisual();
            return;
        }

        _vm.Select(clip);
        _dragClip = clip;
        _dragBefore = clip.Clone();
        _dragStartX = pos.X;
        _dragOriginalStart = clip.SlotStartSamples;
        _dragOriginalEnd = clip.SlotEndSamples;
        _dragChanged = false;

        var leftX = _vm.SampleToX(clip.SlotStartSamples);
        var rightX = _vm.SampleToX(clip.SlotEndSamples);

        _dragMode = Math.Abs(pos.X - leftX) <= EdgeGrabPx
            ? DragMode.ResizeLeft
            : Math.Abs(pos.X - rightX) <= EdgeGrabPx
                ? DragMode.ResizeRight
                : DragMode.Move;

        e.Pointer.Capture(this);
        InvalidateVisual();
    }

    private void OnPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_vm is null) return;
        var pos = e.GetPosition(this);

        if (_isPanning)
        {
            var panDelta = _lastPanPoint.X - pos.X;
            _vm.Pan(panDelta);
            _lastPanPoint = pos;
            InvalidateVisual();
            return;
        }

        if (_isScrubbing)
        {
            _vm.Seek(_vm.Snap(_vm.XToSample(pos.X), !e.KeyModifiers.HasFlag(KeyModifiers.Alt)));
            return;
        }

        if (_dragClip is null || _dragMode == DragMode.None) return;

        var delta = (long)Math.Round((double)_vm.XToSample(pos.X) - _vm.XToSample(_dragStartX));
        var snap = !e.KeyModifiers.HasFlag(KeyModifiers.Alt);
        var minLength = TempoEstimator.EighthNoteSamples(_vm.Bpm <= 1 ? 120 : _vm.Bpm, _vm.Project.SampleRate);

        switch (_dragMode)
        {
            case DragMode.Move:
            {
                var length = _dragOriginalEnd - _dragOriginalStart;
                var newStart = Math.Max(0, _vm.Snap(_dragOriginalStart + delta, snap));
                _dragClip.SlotStartSamples = newStart;
                _dragClip.SlotEndSamples = newStart + length;
                break;
            }
            case DragMode.ResizeLeft:
            {
                var newStart = _vm.Snap(_dragOriginalStart + delta, snap);
                newStart = Math.Clamp(newStart, 0, _dragClip.SlotEndSamples - minLength);
                _dragClip.SlotStartSamples = newStart;
                _dragClip.RecalcSpeedFromSlotAndSrc();
                break;
            }
            case DragMode.ResizeRight:
            {
                var newEnd = _vm.Snap(_dragOriginalEnd + delta, snap);
                newEnd = Math.Max(_dragClip.SlotStartSamples + minLength, newEnd);
                _dragClip.SlotEndSamples = newEnd;
                _dragClip.RecalcSpeedFromSlotAndSrc();
                break;
            }
        }

        _dragChanged = true;
        InvalidateVisual();
    }

    private void OnPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_vm is not null && _dragClip is not null && _dragBefore is not null && _dragChanged)
        {
            _vm.CommitEdit(_dragBefore, _dragClip.Clone());
            if (_vm.SelectedClipId == _dragClip.Id)
                _vm.Select(_dragClip);
        }

        _dragClip = null;
        _dragBefore = null;
        _dragMode = DragMode.None;
        _dragChanged = false;
        _isPanning = false;
        _isScrubbing = false;
        e.Pointer.Capture(null);
        InvalidateVisual();
    }

    private Clip? FindClipAt(double x, double y, double laneTop)
    {
        if (_vm is null || y < laneTop) return null;

        for (int i = _vm.Clips.Count - 1; i >= 0; i--)
        {
            var clip = _vm.Clips[i];
            var left = _vm.SampleToX(clip.SlotStartSamples);
            var right = _vm.SampleToX(clip.SlotEndSamples);
            if (x >= left - 2 && x <= right + 2)
                return clip;
        }

        return null;
    }

    public void UpdatePlayhead()
    {
        Dispatcher.UIThread.Post(InvalidateVisual, DispatcherPriority.Render);
    }
}
