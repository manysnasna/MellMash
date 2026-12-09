using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace MellMash.App.Controls;

/// <summary>Thin ruler of tick marks drawn under a slider, DAW style.</summary>
public sealed class TickStrip : Control
{
    public static readonly StyledProperty<int> TicksProperty =
        AvaloniaProperty.Register<TickStrip, int>(nameof(Ticks), 5);

    public static readonly StyledProperty<IBrush?> StrokeProperty =
        AvaloniaProperty.Register<TickStrip, IBrush?>(nameof(Stroke));

    static TickStrip()
    {
        AffectsRender<TickStrip>(TicksProperty, StrokeProperty);
    }

    public int Ticks
    {
        get => GetValue(TicksProperty);
        set => SetValue(TicksProperty, value);
    }

    public IBrush? Stroke
    {
        get => GetValue(StrokeProperty);
        set => SetValue(StrokeProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);

        var width = Bounds.Width;
        var height = Bounds.Height;
        if (width <= 0 || height <= 0) return;

        var brush = Stroke ?? Brushes.Gray;
        var pen = new Pen(brush, 1);
        var count = Math.Max(2, Ticks);
        const double inset = 5;

        for (var i = 0; i < count; i++)
        {
            var x = Math.Round(inset + (width - inset * 2) * i / (count - 1)) + 0.5;
            var longTick = i == 0 || i == count - 1 || i == count / 2;
            context.DrawLine(pen, new Point(x, 0), new Point(x, longTick ? height : height * 0.55));
        }
    }
}
