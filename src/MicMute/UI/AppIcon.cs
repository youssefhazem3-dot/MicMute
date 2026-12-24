using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MicMute;

public enum IconKind
{
    Microphone, Keyboard, Settings, Popup, Sound, Power, Tray, Shield, Folder, Start, Together, Lock, Update, Info, Tag,
    Sun, Moon, Check, Warning, Window, Quit, Bell
}

/// <summary>One icon of MicMute's own set, for example <c>&lt;m:AppIcon Kind="Lock" Width="16" Height="16" /&gt;</c>.</summary>
public sealed class AppIcon : FrameworkElement
{
    public static readonly DependencyProperty KindProperty = DependencyProperty.Register(nameof(Kind), typeof(IconKind), typeof(AppIcon),
        new FrameworkPropertyMetadata(IconKind.Microphone, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty BrushProperty = DependencyProperty.Register(nameof(Brush), typeof(Brush), typeof(AppIcon),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty IsSlashedProperty = DependencyProperty.Register(nameof(IsSlashed), typeof(bool), typeof(AppIcon),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Crosses the icon out, for a muted microphone.</summary>
    public bool IsSlashed
    {
        get => (bool)GetValue(IsSlashedProperty);
        set => SetValue(IsSlashedProperty, value);
    }

    public IconKind Kind
    {
        get => (IconKind)GetValue(KindProperty);
        set => SetValue(KindProperty, value);
    }

    public Brush? Brush
    {
        get => (Brush?)GetValue(BrushProperty);
        set => SetValue(BrushProperty, value);
    }

    protected override void OnRender(DrawingContext context)
    {
        double scale = Math.Min(ActualWidth, ActualHeight) / IconShapes.Grid;
        if (scale <= 0 || Brush is not Brush brush) return;
        context.PushTransform(new ScaleTransform(scale, scale));
        if (IsSlashed) IconShapes.DrawSlashed(context, Kind, brush);
        else IconShapes.Draw(context, Kind, brush);
        context.Pop();
    }
}

/// <summary>
/// The drawings behind all icons: in the windows, the menus, the popup and the tray. They share one grid of
/// 24 units, one line width and one microphone.
/// </summary>
internal static class IconShapes
{
    public const double Grid = 24;
    private const double LineWidth = 2;

    private static readonly Dictionary<IconKind, (string? Solid, string? Lines)> Paths = new()
    {
        [IconKind.Keyboard] = (null, "M5 5.5h14A2.5 2.5 0 0 1 21.5 8v8a2.5 2.5 0 0 1-2.5 2.5H5A2.5 2.5 0 0 1 2.5 16V8A2.5 2.5 0 0 1 5 5.5zM6.8 9.7h.01M10.3 9.7h.01M13.7 9.7h.01M17.2 9.7h.01M8.5 14.2h7"),
        [IconKind.Settings] = (null, "M3.5 7.5H13M19 7.5h1.5M3.5 16.5H5M11 16.5h9.5M19 7.5a3 3 0 1 1-6 0 3 3 0 0 1 6 0zM11 16.5a3 3 0 1 1-6 0 3 3 0 0 1 6 0z"),
        [IconKind.Popup] = ("M12 7.5a2.75 2.75 0 1 0 0 5.5 2.75 2.75 0 0 0 0-5.5z", "M5 3.5h14A2.5 2.5 0 0 1 21.5 6v8.5A2.5 2.5 0 0 1 19 17H5a2.5 2.5 0 0 1-2.5-2.5V6A2.5 2.5 0 0 1 5 3.5zM8.5 20.8h7"),
        [IconKind.Sound] = (null, "M3.5 9.5v5h3.3l4.7 4v-13l-4.7 4zM15.5 9a4.3 4.3 0 0 1 0 6M18.3 6.2a8.3 8.3 0 0 1 0 11.6"),
        [IconKind.Power] = (null, "M12 3v8.5M7.3 6.2a8 8 0 1 0 9.4 0"),
        [IconKind.Tray] = (null, "M12 3v9.5M8 8.8l4 4 4-4M3.5 14.5v3.2A2.5 2.5 0 0 0 6 20.2h12a2.5 2.5 0 0 0 2.5-2.5v-3.2"),
        [IconKind.Shield] = (null, "M12 2.8l7.5 2.8v5.9c0 4.7-3.1 8-7.5 9.7-4.4-1.7-7.5-5-7.5-9.7V5.6zM8.8 12l2.3 2.3 4.2-4.4"),
        [IconKind.Folder] = (null, "M3 7a2 2 0 0 1 2-2h4.2l2.3 2.5H19a2 2 0 0 1 2 2V17a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2z"),
        [IconKind.Start] = ("M10 8.2v7.6l6-3.8z", "M12 3a9 9 0 1 0 0 18 9 9 0 0 0 0-18z"),
        [IconKind.Together] = (null, "M10 14.2a4.2 4.2 0 0 0 6 .1l2.8-2.8a4.2 4.2 0 0 0-6-5.9l-1.1 1.1M14 9.8a4.2 4.2 0 0 0-6-.1l-2.8 2.8a4.2 4.2 0 0 0 6 5.9l1.1-1.1"),
        [IconKind.Lock] = (null, "M6.5 10.5h11a2 2 0 0 1 2 2v6a2 2 0 0 1-2 2h-11a2 2 0 0 1-2-2v-6a2 2 0 0 1 2-2zM8 10.5V7.2a4 4 0 0 1 8 0v3.3"),
        [IconKind.Update] = (null, "M19.7 12.5a7.7 7.7 0 1 1-2.2-6M19.9 3v4.3h-4.3"),
        [IconKind.Info] = (null, "M12 3a9 9 0 1 0 0 18 9 9 0 0 0 0-18zM12 11.2v5M12 7.8h.01"),
        [IconKind.Tag] = (null, "M3.5 11.2V5A1.5 1.5 0 0 1 5 3.5h6.2l8.7 8.7a1.9 1.9 0 0 1 0 2.6l-5.1 5.1a1.9 1.9 0 0 1-2.6 0zM8 8h.01"),
        [IconKind.Sun] = (null, "M12 8a4 4 0 1 0 0 8 4 4 0 0 0 0-8zM12 2.3V4M12 20v1.7M2.3 12H4M20 12h1.7M5.1 5.1l1.2 1.2M17.7 17.7l1.2 1.2M5.1 18.9l1.2-1.2M17.7 6.3l1.2-1.2"),
        [IconKind.Moon] = (null, "M20.5 14.3A8.7 8.7 0 0 1 9.7 3.5a8.7 8.7 0 1 0 10.8 10.8z"),
        [IconKind.Check] = (null, "M5 12.8l4.6 4.6L19.2 7.2"),
        [IconKind.Warning] = (null, "M12 4L2.8 19.8h18.4zM12 10.2v4.2M12 16.9h.01"),
        [IconKind.Window] = (null, "M5 4.5h14A2.5 2.5 0 0 1 21.5 7v10a2.5 2.5 0 0 1-2.5 2.5H5A2.5 2.5 0 0 1 2.5 17V7A2.5 2.5 0 0 1 5 4.5zM2.5 9.5h19"),
        [IconKind.Quit] = (null, "M9.5 4h-3A2.5 2.5 0 0 0 4 6.5v11A2.5 2.5 0 0 0 6.5 20h3M15 8l4 4-4 4M19 12H9.5"),
        [IconKind.Bell] = (null, "M12 3a5.8 5.8 0 0 0-5.8 5.8c0 5.4-2.2 7.4-2.2 7.4h16s-2.2-2-2.2-7.4A5.8 5.8 0 0 0 12 3zM10 20.2a2.4 2.4 0 0 0 4 0")
    };

    private static readonly Dictionary<IconKind, (Geometry? Solid, Geometry? Lines)> Parsed = new();
    private static readonly Geometry Cradle = Parse("M5.2 11a6.8 6.8 0 0 0 13.6 0M12 17.8v3.8")!;
    private static readonly Geometry Foot = Parse("M8.5 21.6h7")!;

    public static void Draw(DrawingContext context, IconKind kind, Brush brush)
    {
        if (kind == IconKind.Microphone)
        {
            DrawMicrophone(context, brush, capsule: 7.2, line: LineWidth);
            return;
        }
        if (!Parsed.TryGetValue(kind, out var shape))
        {
            (string? solid, string? lines) = Paths[kind];
            Parsed[kind] = shape = (Parse(solid), Parse(lines));
        }
        if (shape.Solid != null) context.DrawGeometry(brush, null, shape.Solid);
        if (shape.Lines != null) context.DrawGeometry(null, Line(brush, LineWidth), shape.Lines);
    }

    /// <summary>The app's microphone. Small pictures need thicker lines, a wider capsule and no foot.</summary>
    public static void DrawMicrophone(DrawingContext context, Brush brush, double capsule, double line, bool foot = true)
    {
        Pen pen = Line(brush, line);
        context.DrawRoundedRectangle(brush, null, new Rect(12 - capsule / 2, 2, capsule, 12.5), capsule / 2, capsule / 2);
        context.DrawGeometry(null, pen, Cradle);
        if (foot) context.DrawGeometry(null, pen, Foot);
    }

    /// <summary>The slash of a muted microphone. A gap in the color of the background keeps it apart from the icon.</summary>
    public static void DrawSlash(DrawingContext context, Brush brush, Brush background, double line, double gap)
    {
        Point start = new(3, 3), end = new(21, 21);
        context.DrawLine(Line(background, line + gap), start, end);
        context.DrawLine(Line(brush, line), start, end);
    }

    // Everything except a band along the slash: a real gap, which fits any background.
    private static readonly Geometry AroundSlash = CreateAroundSlash();

    private static Geometry CreateAroundSlash()
    {
        Geometry band = new LineGeometry(new Point(3, 3), new Point(21, 21)).GetWidenedPathGeometry(Line(Brushes.Black, LineWidth + 2.6));
        Geometry rest = Geometry.Combine(new RectangleGeometry(new Rect(0, 0, Grid, Grid)), band, GeometryCombineMode.Exclude, null);
        rest.Freeze();
        return rest;
    }

    public static void DrawSlashed(DrawingContext context, IconKind kind, Brush brush)
    {
        context.PushClip(AroundSlash);
        Draw(context, kind, brush);
        context.Pop();
        context.DrawLine(Line(brush, LineWidth), new Point(3, 3), new Point(21, 21));
    }

    /// <summary>The tray icon: a small copy of the mic button, light on a dark taskbar and the other way round.</summary>
    public static System.Drawing.Bitmap RenderTrayIcon(int pixels, bool isMuted, bool lightTaskbar)
    {
        Theme theme = Theme.Of(lightTaskbar);
        Brush disc = isMuted ? theme.Brushes["RedBrush"] : lightTaskbar ? theme.Brushes["AccentBrush"] : Brushes.White;
        Brush glyph = isMuted ? Brushes.White : theme.Brushes["OnAccentBrush"];
        return Render(pixels, 16, context =>
        {
            context.DrawEllipse(disc, null, new Point(8, 8), 8, 8);
            context.PushTransform(new MatrixTransform(0.55, 0, 0, 0.55, 1.4, 1.3));
            DrawMicrophone(context, glyph, capsule: 8, line: 2.5, foot: false);
            if (isMuted) DrawSlash(context, glyph, disc, line: 2.8, gap: 3.4);
            context.Pop();
        });
    }

    /// <summary>Draws a square picture whose side is <paramref name="units"/> long.</summary>
    internal static System.Drawing.Bitmap Render(int pixels, double units, Action<DrawingContext> draw)
    {
        var visual = new DrawingVisual();
        using (DrawingContext context = visual.RenderOpen())
        {
            context.PushTransform(new ScaleTransform(pixels / units, pixels / units));
            draw(context);
            context.Pop();
        }
        var target = new RenderTargetBitmap(pixels, pixels, 96, 96, PixelFormats.Pbgra32);
        target.Render(visual);
        var straight = new FormatConvertedBitmap(target, PixelFormats.Bgra32, null, 0);
        var bytes = new byte[pixels * pixels * 4];
        straight.CopyPixels(bytes, pixels * 4, 0);
        var bitmap = new System.Drawing.Bitmap(pixels, pixels, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        var data = bitmap.LockBits(new System.Drawing.Rectangle(0, 0, pixels, pixels), System.Drawing.Imaging.ImageLockMode.WriteOnly, bitmap.PixelFormat);
        try { Marshal.Copy(bytes, 0, data.Scan0, bytes.Length); }
        finally { bitmap.UnlockBits(data); }
        return bitmap;
    }

    private static Pen Line(Brush brush, double width)
    {
        var pen = new Pen(brush, width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        if (pen.CanFreeze && brush.IsFrozen) pen.Freeze();
        return pen;
    }

    private static Geometry? Parse(string? path)
    {
        if (path == null) return null;
        Geometry geometry = Geometry.Parse(path);
        geometry.Freeze();
        return geometry;
    }
}
