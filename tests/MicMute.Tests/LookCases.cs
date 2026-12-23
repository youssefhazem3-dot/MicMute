using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace MicMute.Tests;

/// <summary>Typeface, text sizes and switches.</summary>
internal static class LookCases
{
    private static readonly double[] Sizes = { AppFont.Small, AppFont.Normal, AppFont.Title, AppFont.Large };

    public static void Run(Action<string, Action> test)
    {
        test("look: every text uses the built-in Figtree, in a real weight and one of four sizes", EveryTextUsesFigtree);
        test("look: the four text sizes draw clean edges", SizesDrawCleanEdges);
        test("look: letters Figtree lacks come from Windows' fonts", OtherScriptsAreReadable);
        test("look: nothing is cut off, in any state", NothingIsCutOff);
        test("look: a text changed before the window appears keeps its box in step", BoxesFollowTheirText);
        test("look: switches are 52x30, flat and symmetrical", Switches);
        test("look: the tray menu uses Figtree and hides a shortcut that does not fit", TrayMenu);
    }

    private static IEnumerable<DependencyObject> All(DependencyObject root)
    {
        yield return root;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            foreach (DependencyObject child in All(VisualTreeHelper.GetChild(root, i))) yield return child;
    }

    private static void Pump(int milliseconds = 60)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(milliseconds) };
        timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }

    /// <summary>Waits until nothing in the control is animated any more, however slow the PC is.</summary>
    private static void PumpUntilStill(FrameworkElement control)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        bool Moving() => All(control).OfType<UIElement>().Any(e => e.HasAnimatedProperties
            || e.RenderTransform is TransformGroup group && group.Children.Any(t => t.HasAnimatedProperties));
        do Pump(40); while (Moving() && clock.ElapsedMilliseconds < 5000);
    }

    /// <summary>Opens the main window, Settings and both menus outside the screen and hands over each of them.</summary>
    private static void WithEverythingOpen(Action<MainWindow, Dictionary<string, FrameworkElement>> check)
    {
        var microphones = new FakeMicrophones();
        microphones.Plug("USB");
        using var audio = new AudioController(() => microphones);
        audio.SetTargetDevice("");
        audio.Settle();
        var window = new MainWindow(audio) { ShowActivated = false, Left = -5000, Top = 0 };
        try
        {
            WindowFade.Present(window);
            window.panelHeroModeChips!.Visibility = window.chipMuteLock!.Visibility = window.chipSyncAllMics!.Visibility = Visibility.Visible;
            window.OpenSettingsWindow();
            window.popupAppMenu!.IsOpen = true;
            Pump();
            window.cbDevices.IsDropDownOpen = true;
            Pump(300);
            check(window, new Dictionary<string, FrameworkElement>
            {
                ["main window"] = window,
                ["Settings"] = window.SettingsPopupWindow,
                ["microphone list"] = (FrameworkElement)window.cbDevices.Template.FindName("dropDownBorder", window.cbDevices),
                ["app menu"] = window.borderAppMenu!,
            });
        }
        finally { window.Close(); }
    }

    private static void EveryTextUsesFigtree() => WithEverythingOpen((_, places) =>
    {
        var popup = new OsdWindow();
        places["mute popup"] = popup;
        try
        {
            popup.Left = popup.Top = -5000;
            popup.Show();
            foreach ((string place, FrameworkElement root) in places)
            {
                Check.Equal(TextHintingMode.Animated, TextOptions.GetTextHintingMode(root), place + ": true letter shapes");
                int seen = 0;
                foreach (FrameworkElement element in All(root).OfType<FrameworkElement>().Where(e => e is TextBlock or TextBox))
                {
                    string text = element is TextBlock block ? block.Text : ((TextBox)element).Text;
                    string where = $"{place}, '{text}': ";
                    double size = TextElement(element, Control.FontSizeProperty, TextBlock.FontSizeProperty, 0.0);
                    var typeface = new Typeface(
                        TextElement(element, Control.FontFamilyProperty, TextBlock.FontFamilyProperty, new FontFamily()), FontStyles.Normal,
                        TextElement(element, Control.FontWeightProperty, TextBlock.FontWeightProperty, FontWeights.Normal), FontStretches.Normal);
                    Check.True(typeface.TryGetGlyphTypeface(out GlyphTypeface glyphs), where + "no typeface");
                    Check.True(glyphs.FontUri.ToString().Contains("figtree", StringComparison.OrdinalIgnoreCase), where + glyphs.FontUri);
                    Check.True(glyphs.FontUri.Scheme == "pack", where + "must come from the program itself");
                    Check.Equal(typeface.Weight, glyphs.Weight, where + "weight must exist in the font");
                    Check.Equal(StyleSimulations.None, glyphs.StyleSimulations, where);
                    Check.True(Sizes.Contains(size), where + "size " + size);
                    Check.Equal(TextRenderingMode.Grayscale, TextOptions.GetTextRenderingMode(element), where);
                    Check.Equal(TextFormattingMode.Ideal, TextOptions.GetTextFormattingMode(element), where);
                    seen++;
                }
                Check.True(seen > 0, place + " has no text");
            }
        }
        finally { popup.Close(); }
    });

    private static T TextElement<T>(FrameworkElement element, DependencyProperty control, DependencyProperty block, T _) =>
        (T)element.GetValue(element is TextBlock ? block : control);

    /// <summary>
    /// Draws a "T". Its bar must fill one row of pixels, with at most a faint row above it, and nothing may hang below
    /// the line. At a bad size, such as 11.6, the bar is smeared evenly over two rows.
    /// </summary>
    private static void SizesDrawCleanEdges()
    {
        foreach (double size in Sizes)
        foreach (FontWeight weight in new[] { FontWeights.Normal, FontWeights.Medium, FontWeights.SemiBold })
        {
            string where = $"{size} {weight}: ";
            double[] rows = InkPerRow(size, weight);
            double full = rows.Max();
            int first = Array.FindIndex(rows, r => r > full * 0.05);
            if (rows[first] < full * 0.36) first++; // the faint row
            Check.True(rows[first] > full * 0.85, $"{where}the top is blurred: {string.Join(" ", rows.Select(r => (r / full).ToString("F1")))}");
            if (weight != FontWeights.SemiBold) Check.True(rows[first + 1] < full * 0.7, where + "the bar covers two rows");
            int last = Array.FindLastIndex(rows, r => r > full * 0.05);
            Check.True(rows[last] > rows[last - 2] * 0.85, where + "the foot is blurred");
        }
        double[] bad = InkPerRow(11.6, FontWeights.Normal);
        Check.True(bad.Count(r => r > bad.Max() * 0.85) == 2, "the check itself must notice a bad size");
    }

    private static double[] InkPerRow(double size, FontWeight weight)
    {
        var text = new TextBlock { Text = "T", FontFamily = AppFont.Family, FontSize = size, FontWeight = weight, Foreground = Brushes.White };
        TextOptions.SetTextHintingMode(text, TextHintingMode.Animated);
        TextOptions.SetTextRenderingMode(text, TextRenderingMode.Grayscale);
        text.Measure(new Size(40, 40));
        text.Arrange(new Rect(0, 0, 40, 40));
        var picture = new RenderTargetBitmap(40, 40, 96, 96, PixelFormats.Pbgra32);
        picture.Render(text);
        var pixels = new byte[40 * 40 * 4];
        picture.CopyPixels(pixels, 160, 0);
        return Enumerable.Range(0, 40).Select(y => Enumerable.Range(0, 40).Sum(x => (double)pixels[y * 160 + x * 4 + 3])).ToArray();
    }

    private static void OtherScriptsAreReadable()
    {
        var text = new TextBlock { Text = "Mic Микрофон", FontFamily = AppFont.Family, FontSize = AppFont.Normal };
        text.Measure(new Size(400, 40));
        text.Arrange(new Rect(0, 0, 400, 40));
        var runs = new List<GlyphRun>();
        void Collect(Drawing drawing)
        {
            if (drawing is DrawingGroup group) foreach (Drawing child in group.Children) Collect(child);
            else if (drawing is GlyphRunDrawing glyphs) runs.Add(glyphs.GlyphRun);
        }
        Collect(VisualTreeHelper.GetDrawing(text));
        Check.True(runs.Any(r => r.GlyphTypeface.FontUri.ToString().Contains("figtree", StringComparison.OrdinalIgnoreCase)), "Latin letters stay Figtree");
        Check.True(runs.Any(r => r.GlyphTypeface.FontUri.IsFile), "other letters come from an installed font");
        Check.True(runs.All(r => r.GlyphIndices.All(g => g != 0)), "no letter may be an empty box");
    }

    private static void NothingIsCutOff() => WithEverythingOpen((window, places) =>
    {
        foreach (string status in new[] { "MICROPHONE LIVE", "MICROPHONE MUTED", "NO MICROPHONE" })
        {
            Size needed = FreeSize(window.tbStatusText!, status, double.PositiveInfinity);
            const double dot = 13;
            double room = window.borderStatusCapsule!.ActualWidth - window.borderStatusCapsule.Padding.Left - window.borderStatusCapsule.Padding.Right - 2;
            Check.True(needed.Width + dot <= room, $"'{status}' needs {needed.Width + dot}, the pill has {room}");
        }
        foreach ((string place, FrameworkElement root) in places)
        foreach (TextBlock text in All(root).OfType<TextBlock>().Where(t => t.IsVisible && t.Text.Length > 0 && t.TextTrimming == TextTrimming.None))
        {
            Size needed = FreeSize(text, text.Text, text.TextWrapping == TextWrapping.NoWrap ? double.PositiveInfinity : text.ActualWidth + 0.5);
            Check.True(text.ActualWidth + 1 >= needed.Width && text.ActualHeight + 1 >= needed.Height,
                $"{place}: '{text.Text}' has {text.ActualWidth:F0}x{text.ActualHeight:F0}, needs {needed.Width:F0}x{needed.Height:F0}");
        }
    });

    /// <summary>The room a text wants. The size of the text on screen says nothing: WPF reports a cut-off text as fitting.</summary>
    private static Size FreeSize(TextBlock like, string text, double width)
    {
        var free = new TextBlock { Text = text, FontFamily = like.FontFamily, FontSize = like.FontSize, FontWeight = like.FontWeight, TextWrapping = like.TextWrapping, LineHeight = like.LineHeight };
        free.Measure(new Size(width, double.PositiveInfinity));
        return free.DesiredSize;
    }

    private static void BoxesFollowTheirText()
    {
        using var audio = TestAudio.WithoutMicrophone();
        var window = new MainWindow(audio) { ShowActivated = false, Left = -5000, Top = 0 };
        try
        {
            Pump(); // the hidden window is laid out with "Insert"
            foreach (System.Windows.Input.Key key in new[] { System.Windows.Input.Key.F1, System.Windows.Input.Key.PrintScreen })
            {
                window.DisplayHotkey(key, System.Windows.Input.ModifierKeys.None);
                window.tbStatusText!.Text = "MICROPHONE MUTED";
                WindowFade.Present(window);
                var box = (Border)window.tbHeroHotkey!.Parent;
                Check.Equal(window.tbHeroHotkey.DesiredSize.Width + box.Padding.Left + box.Padding.Right + box.BorderThickness.Left + box.BorderThickness.Right, box.ActualWidth, $"{key}: the key must fit its text");
                Check.True(((FrameworkElement)window.tbStatusText.Parent).ActualWidth >= window.tbStatusText.DesiredSize.Width + 13, "the status must not be cut off");
                window.Hide();
            }
        }
        finally { window.Close(); }
    }

    private static void Switches() => WithEverythingOpen((window, _) =>
    {
        CheckBox box = window.cbEnableOsd;
        T Part<T>(string name) where T : class => box.Template.FindName(name, box) as T ?? throw new Exception("missing " + name);
        Check.Equal(new Size(52, 30), new Size(box.ActualWidth, box.ActualHeight), "the size must stay as it was");
        var track = Part<Border>("trackOn");
        var knob = Part<Ellipse>("knob");
        Rect Knob() => knob.TransformToAncestor(box).TransformBounds(new Rect(knob.RenderSize));

        foreach (bool light in new[] { false, true })
        {
            window.SetLightMode(light);
            foreach (bool on in new[] { true, false, true })
            {
                box.IsChecked = on;
                PumpUntilStill(box);
                Rect at = Knob();
                Check.Equal(24.0, Math.Round(at.Width, 3), "the knob is round at rest");
                Check.Equal(3.0, Math.Round(on ? 52 - at.Right : at.Left, 3), $"on={on}: the knob needs the same gap at both ends");
                Check.Equal(3.0, Math.Round(at.Top, 3));
                foreach ((string name, bool visible) in new[] { ("trackOff", !on), ("knob", !on), ("trackOn", on), ("knobOn", on) })
                    Check.Equal(visible ? 1.0 : 0.0, Part<FrameworkElement>(name).Opacity, $"light={light} on={on} {name}");
                Check.True(!track.HasAnimatedProperties, "nothing may keep running");
            }
            Color onTrack = ((SolidColorBrush)track.Background).Color, offTrack = ((SolidColorBrush)Part<Border>("trackOff").Background).Color;
            Color onKnob = ((SolidColorBrush)Part<Ellipse>("knobOn").Fill).Color, offKnob = ((SolidColorBrush)knob.Fill).Color;
            Check.True(Contrast(onTrack, onKnob) > 4.5, "the knob must stand out when on");
            Check.True(Contrast(offTrack, offKnob) > 1.4, "the knob must be visible when off");
            Check.True(Contrast(onTrack, offTrack) > 4.5, "on and off must differ at a glance");
        }
        int shapes = All(box).Count(e => e is Shape || e is Border { Background: not null });
        Check.Equal(4, shapes, "a track and a knob, each with an on and an off color");
        Check.True(All(box).OfType<UIElement>().All(e => e.Effect == null && e.CacheMode == null), "no shadows, glows or stored pictures");
    });

    private static double Contrast(Color a, Color b)
    {
        static double Light(Color c)
        {
            static double Part(byte v) { double s = v / 255.0; return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4); }
            return 0.2126 * Part(c.R) + 0.7152 * Part(c.G) + 0.0722 * Part(c.B);
        }
        double x = Light(a), y = Light(b);
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    private static void TrayMenu()
    {
        using System.Drawing.Font font = AppFont.CreateTrayFont(AppFont.Normal);
        Check.True(font.Name.StartsWith("Figtree", StringComparison.Ordinal), font.Name);

        byte[] Draw(string? shortcut)
        {
            using var menu = new App.LiquidGlassContextMenu { Font = font };
            menu.Renderer = new App.LiquidGlassMenuRenderer(menu);
            menu.Items.Add(new System.Windows.Forms.ToolStripMenuItem("Unmute Mic") { AutoSize = false, Size = new System.Drawing.Size(192, 29), Tag = shortcut });
            menu.PerformLayout();
            menu.Size = menu.GetPreferredSize(System.Drawing.Size.Empty);
            menu.CreateControl();
            using var picture = new System.Drawing.Bitmap(menu.Width, menu.Height);
            menu.DrawToBitmap(picture, new System.Drawing.Rectangle(System.Drawing.Point.Empty, menu.Size));
            using var stream = new System.IO.MemoryStream();
            picture.Save(stream, System.Drawing.Imaging.ImageFormat.Bmp);
            return stream.ToArray();
        }

        byte[] plain = Draw(null);
        Check.True(!plain.SequenceEqual(Draw("Insert")), "a short shortcut is shown");
        Check.True(plain.SequenceEqual(Draw("Ctrl+Shift+Insert")), "a long one must not be drawn over the label");
    }
}
