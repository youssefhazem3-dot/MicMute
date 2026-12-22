using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Shapes;

namespace MicMute;

/// <summary>
/// Animated properties for control templates. A trigger only names the state it wants, for example
/// <c>&lt;Setter TargetName="border" Property="m:Motion.PressScale" Value="0.965" /&gt;</c>, and
/// <see cref="UiMotion"/> moves the element there and back. Elements that scale or turn need
/// <c>RenderTransformOrigin="0.5,0.5"</c>.
/// </summary>
public static class Motion
{
    /// <summary>Size while the pointer is over the control.</summary>
    public static readonly DependencyProperty HoverScaleProperty = Register("HoverScale", 1.0, (e, v, animate) =>
        Scale(Parts.Of(e).Hover, v, animate));

    /// <summary>Size while pressed; independent of hover, so the two never fight.</summary>
    public static readonly DependencyProperty PressScaleProperty = Register("PressScale", 1.0, (e, v, animate) =>
        Scale(Parts.Of(e).Press, v, animate));

    public static readonly DependencyProperty AngleProperty = Register("Angle", 0.0, (e, v, animate) =>
        UiMotion.To(Parts.Of(e).Turn, RotateTransform.AngleProperty, v, UiMotion.Normal, animate));

    /// <summary>Horizontal position. The element stretches slightly while it travels.</summary>
    public static readonly DependencyProperty SlideXProperty = Register("SlideX", 0.0, (e, v, animate) =>
    {
        UiMotion.To(Parts.Of(e).Move, TranslateTransform.XProperty, v, UiMotion.Normal, animate);
        UiMotion.Pulse(Parts.Of(e).Stretch, ScaleTransform.ScaleXProperty, 1.12, 1.0, UiMotion.Normal, animate);
    });

    /// <summary>Opacity.</summary>
    public static readonly DependencyProperty FadeProperty = Register("Fade", 1.0, (e, v, animate) =>
        UiMotion.To(e, UIElement.OpacityProperty, v, UiMotion.Normal, animate));

    /// <summary>How much of a <see cref="Line"/> is drawn, from 0 (nothing) to 1, starting at its first point.</summary>
    public static readonly DependencyProperty DrawProperty = Register("Draw", 1.0, (e, v, animate) =>
    {
        if (e is not Line line) return;
        if (line.IsLoaded)
        {
            DrawLine(line, v, animate);
            return;
        }
        // While a template is being built, the line does not know its own length yet.
        line.Opacity = v > 0 ? 1.0 : 0.0;
        line.Loaded -= DrawWhenLoaded;
        line.Loaded += DrawWhenLoaded;
    });

    private static void DrawWhenLoaded(object sender, RoutedEventArgs e)
    {
        var line = (Line)sender;
        line.Loaded -= DrawWhenLoaded;
        DrawLine(line, GetDraw(line), animate: false);
    }

    /// <summary>Sends out one fading ring each time the value changes while the control is visible.</summary>
    public static readonly DependencyProperty RippleProperty = Register("Ripple", 0.0, (e, _, animate) =>
    {
        Parts parts = Parts.Of(e);
        if (!animate || !UiMotion.Enabled) return; // the ring is invisible at rest
        UiMotion.To(parts.Hover, ScaleTransform.ScaleXProperty, 1.22, UiMotion.Slow, from: 0.95);
        UiMotion.To(parts.Hover, ScaleTransform.ScaleYProperty, 1.22, UiMotion.Slow, from: 0.95);
        UiMotion.To(e, UIElement.OpacityProperty, 0.0, UiMotion.Slow, from: 0.5);
    });

    public static double GetHoverScale(DependencyObject o) => (double)o.GetValue(HoverScaleProperty);
    public static void SetHoverScale(DependencyObject o, double value) => o.SetValue(HoverScaleProperty, value);
    public static double GetPressScale(DependencyObject o) => (double)o.GetValue(PressScaleProperty);
    public static void SetPressScale(DependencyObject o, double value) => o.SetValue(PressScaleProperty, value);
    public static double GetAngle(DependencyObject o) => (double)o.GetValue(AngleProperty);
    public static void SetAngle(DependencyObject o, double value) => o.SetValue(AngleProperty, value);
    public static double GetSlideX(DependencyObject o) => (double)o.GetValue(SlideXProperty);
    public static void SetSlideX(DependencyObject o, double value) => o.SetValue(SlideXProperty, value);
    public static double GetFade(DependencyObject o) => (double)o.GetValue(FadeProperty);
    public static void SetFade(DependencyObject o, double value) => o.SetValue(FadeProperty, value);
    public static double GetDraw(DependencyObject o) => (double)o.GetValue(DrawProperty);
    public static void SetDraw(DependencyObject o, double value) => o.SetValue(DrawProperty, value);
    public static double GetRipple(DependencyObject o) => (double)o.GetValue(RippleProperty);
    public static void SetRipple(DependencyObject o, double value) => o.SetValue(RippleProperty, value);

    /// <summary>Draws or retracts a line from its first point. Dash lengths are measured in stroke widths.</summary>
    internal static void DrawLine(Line line, double amount, bool animate)
    {
        double length = Math.Sqrt(Math.Pow(line.X2 - line.X1, 2) + Math.Pow(line.Y2 - line.Y1, 2)) / line.StrokeThickness;
        if (line.StrokeDashArray.Count == 0 || line.StrokeDashArray[0] != length) line.StrokeDashArray = new DoubleCollection { length, length + 10 };
        UiMotion.To(line, Shape.StrokeDashOffsetProperty, length * (1 - amount), UiMotion.Normal, animate);
        // A retracted line would still leave its round end as a dot. It stays solid while it moves and is gone
        // by the time it arrives; a line being drawn is solid at once.
        if (amount > 0) UiMotion.Stop(line, UIElement.OpacityProperty, 1.0);
        else UiMotion.To(line, UIElement.OpacityProperty, 0.0, UiMotion.Quick, animate, leaving: true);
    }

    private static void Scale(ScaleTransform transform, double value, bool animate)
    {
        UiMotion.To(transform, ScaleTransform.ScaleXProperty, value, UiMotion.Quick, animate);
        UiMotion.To(transform, ScaleTransform.ScaleYProperty, value, UiMotion.Quick, animate);
    }

    private static DependencyProperty Register(string name, double rest, Action<FrameworkElement, double, bool> apply) =>
        DependencyProperty.RegisterAttached(name, typeof(double), typeof(Motion), new PropertyMetadata(rest, (d, e) =>
        {
            if (d is FrameworkElement element) apply(element, (double)e.NewValue, element.IsLoaded && element.IsVisible);
        }));

    /// <summary>One set of transforms per element, created on first use.</summary>
    private sealed class Parts
    {
        private static readonly DependencyProperty PartsProperty = DependencyProperty.RegisterAttached("Parts", typeof(Parts), typeof(Motion));

        public readonly ScaleTransform Stretch = new();
        public readonly ScaleTransform Press = new();
        public readonly ScaleTransform Hover = new();
        public readonly RotateTransform Turn = new();
        public readonly TranslateTransform Move = new();

        public static Parts Of(FrameworkElement element)
        {
            if (element.GetValue(PartsProperty) is Parts existing) return existing;
            var parts = new Parts();
            element.RenderTransform = new TransformGroup { Children = { parts.Stretch, parts.Press, parts.Hover, parts.Turn, parts.Move } };
            element.SetValue(PartsProperty, parts);
            return parts;
        }
    }
}
