using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace MicMute;

/// <summary>
/// Changes a window's colors with a crossfade: a picture of the old look covers the window and fades away.
/// The picture lies exactly over the original, pixel for pixel, so nothing moves when it appears.
/// </summary>
internal sealed class ThemeCrossfade
{
    private readonly Window _window;
    private readonly FrameworkElement _frame;
    private readonly Rectangle _cover;

    /// <param name="frame">What the picture shows.</param>
    /// <param name="cover">An empty rectangle inside <paramref name="frame"/>, above everything else.</param>
    public ThemeCrossfade(Window window, FrameworkElement frame, Rectangle cover)
    {
        _window = window;
        _frame = frame;
        _cover = cover;
    }

    /// <summary>Call before the colors change. Returns false when the change should be immediate.</summary>
    public bool Begin()
    {
        if (!UiMotion.Enabled || !_window.IsLoaded || !_window.IsVisible || _frame.ActualWidth <= 0)
        {
            Clear();
            return false;
        }
        try
        {
            DpiScale dpi = VisualTreeHelper.GetDpi(_window);
            double fit = ((MatrixTransform)_frame.TransformToAncestor(_window)).Matrix.M11; // below 1 on small screens
            double scaleX = dpi.DpiScaleX * fit, scaleY = dpi.DpiScaleY * fit;
            var picture = new RenderTargetBitmap(Pixels(_frame.ActualWidth * scaleX), Pixels(_frame.ActualHeight * scaleY), 96 * scaleX, 96 * scaleY, PixelFormats.Pbgra32);
            picture.Render(_frame);
            picture.Freeze();
            var brush = new ImageBrush(picture) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top };
            brush.Freeze();

            // The cover sits inside the frame's border; extend it over the border too.
            var parent = (FrameworkElement)VisualTreeHelper.GetParent(_cover);
            Point inset = parent.TranslatePoint(new Point(), _frame);
            _cover.Margin = new Thickness(-inset.X, -inset.Y,
                inset.X + parent.ActualWidth - _frame.ActualWidth, inset.Y + parent.ActualHeight - _frame.ActualHeight);
            _cover.Fill = brush;
            _cover.Visibility = Visibility.Visible;
            UiMotion.Stop(_cover, UIElement.OpacityProperty, 1.0);
            return true;
        }
        catch (Exception ex)
        {
            DiagnosticLogger.LogError("Theme crossfade failed", ex);
            Clear();
            return false;
        }
    }

    /// <summary>Call once the window has settled in its new colors.</summary>
    public void Fade()
    {
        if (_cover.Visibility == Visibility.Visible)
            UiMotion.To(_cover, UIElement.OpacityProperty, 0.0, UiMotion.Slow, finished: Clear);
    }

    /// <summary>Removes the picture and frees its memory.</summary>
    public void Clear()
    {
        UiMotion.Stop(_cover, UIElement.OpacityProperty, 0.0);
        _cover.Visibility = Visibility.Collapsed;
        _cover.Fill = null;
    }

    private static int Pixels(double length) => Math.Max(1, (int)Math.Ceiling(length - 0.01));
}
