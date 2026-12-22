using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace MicMute;

/// <summary>
/// Shows and hides a whole window: its frame fades while the content settles into place. Nothing is resized,
/// so each frame only blends pictures that are already drawn. Showing a window that is still fading out
/// simply turns the fade around.
/// </summary>
internal sealed class WindowFade
{
    private readonly Window _window;
    private readonly FrameworkElement _frame;
    private readonly FrameworkElement _content;
    private readonly TranslateTransform _move = new();
    private int _version;

    public WindowFade(Window window, FrameworkElement frame, FrameworkElement content)
    {
        _window = window;
        _frame = frame;
        _content = content;
        _content.RenderTransform = _move;
    }

    /// <summary>
    /// Shows a hidden window. Its layout is finished first: if a text changed while the window was hidden, WPF would
    /// otherwise measure it too late and leave the box around it at the old width, cutting off letters.
    /// </summary>
    public static void Present(Window window)
    {
        window.UpdateLayout();
        window.Show();
    }

    /// <summary>Makes the window's contents invisible before the window itself appears, to avoid a flash.</summary>
    public void Prepare() => UiMotion.Stop(_frame, UIElement.OpacityProperty, 0.0);

    /// <param name="appearing">True when the window was hidden; false to turn a running fade-out around.</param>
    /// <param name="offset">Where the content starts, relative to its final position.</param>
    public void Show(bool appearing, Vector offset)
    {
        int version = ++_version;
        if (!_window.IsLoaded || !_window.IsVisible || !UiMotion.Enabled)
        {
            Reset();
            return;
        }
        UiMotion.EnableCache(_content, _window);
        if (!appearing)
        {
            Reveal();
            return;
        }
        UiMotion.Stop(_frame, UIElement.OpacityProperty, 0.0);
        UiMotion.Stop(_move, TranslateTransform.XProperty, offset.X);
        UiMotion.Stop(_move, TranslateTransform.YProperty, offset.Y);
        // Let the first, still invisible frame draw everything, so the visible part starts without a hitch.
        _window.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => { if (version == _version) Reveal(); }));
    }

    private void Reveal()
    {
        UiMotion.To(_move, TranslateTransform.XProperty, 0.0, UiMotion.Normal);
        UiMotion.To(_move, TranslateTransform.YProperty, 0.0, UiMotion.Normal);
        UiMotion.To(_frame, UIElement.OpacityProperty, 1.0, UiMotion.Normal, finished: Reset);
    }

    /// <summary>Fades out, then runs <paramref name="hidden"/>, unless the window is shown again meanwhile.</summary>
    public void Hide(Action hidden)
    {
        _version++;
        UiMotion.EnableCache(_content, _window);
        UiMotion.To(_frame, UIElement.OpacityProperty, 0.0, UiMotion.Quick, animate: _window.IsLoaded && _window.IsVisible, leaving: true, finished: hidden);
    }

    /// <summary>Fully visible, in place, nothing running and no picture kept in memory.</summary>
    public void Reset()
    {
        _version++;
        UiMotion.Stop(_frame, UIElement.OpacityProperty, 1.0);
        UiMotion.Stop(_move, TranslateTransform.XProperty, 0.0);
        UiMotion.Stop(_move, TranslateTransform.YProperty, 0.0);
        UiMotion.ClearCache(_content);
    }
}
