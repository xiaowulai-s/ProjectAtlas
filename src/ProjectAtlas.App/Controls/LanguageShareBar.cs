using System.Collections;
using System.Windows;
using System.Windows.Media;
using ProjectAtlas.Core.Domain;

namespace ProjectAtlas.App.Controls;

public sealed class LanguageShareBar : FrameworkElement
{
    public static readonly DependencyProperty SegmentsProperty = DependencyProperty.Register(
        nameof(Segments),
        typeof(IEnumerable),
        typeof(LanguageShareBar),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public IEnumerable? Segments
    {
        get => (IEnumerable?)GetValue(SegmentsProperty);
        set => SetValue(SegmentsProperty, value);
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        base.OnRender(drawingContext);

        var width = ActualWidth;
        var height = ActualHeight;
        if (width <= 0 || height <= 0)
        {
            return;
        }

        var track = new SolidColorBrush(Color.FromRgb(235, 239, 246));
        drawingContext.DrawRoundedRectangle(track, null, new Rect(0, 0, width, height), 3, 3);

        var segments = Segments?
            .OfType<GitHubLanguageBarSegment>()
            .Where(segment => segment.WidthWeight > 0)
            .ToList();
        if (segments is null || segments.Count == 0)
        {
            return;
        }

        var total = segments.Sum(segment => segment.WidthWeight);
        if (total <= 0)
        {
            return;
        }

        var gap = segments.Count > 1 ? 2d : 0d;
        var usableWidth = Math.Max(0, width - gap * (segments.Count - 1));
        var x = 0d;
        foreach (var segment in segments)
        {
            var segmentWidth = Math.Max(1d, usableWidth * segment.WidthWeight / total);
            var brush = CreateBrush(segment.ColorHex);
            drawingContext.DrawRoundedRectangle(
                brush,
                null,
                new Rect(x, 0, segmentWidth, height),
                3,
                3);
            x += segmentWidth + gap;
        }
    }

    private static Brush CreateBrush(string hex)
    {
        try
        {
            return (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
        }
        catch
        {
            return Brushes.SlateGray;
        }
    }
}
