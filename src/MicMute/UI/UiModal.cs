using System.Windows;
using System.Windows.Media;

namespace MicMute;

/// <summary>Shows and hides the confirmation overlay that both windows contain.</summary>
internal static class UiModal
{
    public static void Show(UIElement overlay, TranslateTransform? card, bool animate)
    {
        if (overlay.Visibility != Visibility.Visible)
        {
            UiMotion.Stop(overlay, UIElement.OpacityProperty, 0.0);
            UiMotion.Stop(card, TranslateTransform.YProperty, 8.0);
            overlay.Visibility = Visibility.Visible;
        }
        UiMotion.To(overlay, UIElement.OpacityProperty, 1.0, UiMotion.Normal, animate);
        UiMotion.To(card, TranslateTransform.YProperty, 0.0, UiMotion.Normal, animate);
    }

    public static void Hide(UIElement? overlay, bool animate)
    {
        if (overlay == null || overlay.Visibility != Visibility.Visible) return;
        UiMotion.To(overlay, UIElement.OpacityProperty, 0.0, UiMotion.Quick, animate, leaving: true, finished: () => overlay.Visibility = Visibility.Collapsed);
    }
}
