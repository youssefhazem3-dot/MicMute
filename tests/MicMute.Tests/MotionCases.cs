using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace MicMute.Tests;

internal static class MotionCases
{
    public static void Run(Action<string, Action> run)
    {
        // These look at moments in the middle of an animation of 120-260 ms. A busy PC can skip past one, so a
        // failure only counts when it happens three times in a row; a real fault does.
        void test(string name, Action body) => run(name, () =>
        {
            for (int attempt = 1; ; attempt++)
            {
                try { body(); return; }
                catch (Exception) when (attempt < 3) { Pump(200); }
            }
        });
        test("motion 1: animations follow the screen, without a frame rate of their own", NoFrameRateCap);
        test("motion 2: windows fade and settle without being resized", WindowsAreNotResized);
        test("motion 3: with Windows' animation effects off, everything changes at once", RespectsWindowsSetting);
        test("motion 4: muting and unmuting both animate the button", MuteButtonAnimatesBothWays);
        test("motion 5: the popup changes smoothly while visible and appears with its final state", PopupChangesSmoothly);
        test("motion 6: reopening Settings while it closes continues from there", ReopeningContinues);
        test("motion 6: reopening the menu and un-minimizing continue too", MenuAndWindowTurnAround);
        test("motion 7: there are exactly three timings", ThreeTimings);
        test("motion: a theme change starts from exactly the picture on screen", ThemeChangeDoesNotJump);
        test("motion: an interrupted animation never runs its follow-up and leaves no clock behind", InterruptionIsSafe);
        test("motion: closing to the tray fades out and the window comes back intact", ClosingToTray);
    }

    private static void Pump(int milliseconds)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(milliseconds) };
        timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }

    /// <summary>Waits for a moment in the middle of an animation, however busy the PC is.</summary>
    private static void PumpUntil(Func<bool> reached, string message)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        bool done = false;
        EventHandler sample = (_, _) => done |= reached();
        CompositionTarget.Rendering += sample;
        try
        {
            while (!done && clock.ElapsedMilliseconds < 2000)
            {
                var frame = new DispatcherFrame();
                Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => frame.Continue = false));
                Dispatcher.PushFrame(frame);
            }
        }
        finally { CompositionTarget.Rendering -= sample; }
        Check.True(done, message);
    }

    private static bool Between(double value, double low, double high) => value > low && value < high;

    private static T Part<T>(Control control, string name) where T : class =>
        control.Template.FindName(name, control) as T ?? throw new Exception("missing template part " + name);

    /// <summary>Samples a value until the time is up.</summary>
    private static List<double> Watch(Func<double> value, int milliseconds)
    {
        var samples = new List<double>();
        EventHandler sample = (_, _) => samples.Add(value());
        CompositionTarget.Rendering += sample;
        try { Pump(milliseconds); } finally { CompositionTarget.Rendering -= sample; }
        return samples;
    }

    private static void NoFrameRateCap()
    {
        using var file = System.IO.File.OpenRead(typeof(App).Assembly.Location);
        using var image = new PEReader(file);
        MetadataReader code = image.GetMetadataReader();
        var used = code.MemberReferences.Select(m => code.GetString(code.GetMemberReference(m).Name)).ToList();
        Check.True(used.Contains("BeginAnimation"), "the list of used members must be readable");
        Check.True(!used.Any(name => name.Contains("DesiredFrameRate")), "a frame rate cap makes animations stutter (see UiMotion)");
    }

    private static void WindowsAreNotResized()
    {
        using var audio = TestAudio.WithoutMicrophone();
        var window = new MainWindow(audio);
        try
        {
            window.PlayOpenFromTrayAnimation();
            Check.Equal(0.0, window.rootBorder!.Opacity, "it must start invisible");
            var opacity = Watch(() => window.rootBorder.Opacity, 420);
            Check.True(opacity.Any(o => Between(o, 0.05, 0.95)), "it must fade in");
            Check.Equal(1.0, window.rootBorder.Opacity);
            Check.Equal(Matrix.Identity, window.rootBorder.RenderTransform.Value, "the frame must never be scaled or moved");
            Check.Equal(Matrix.Identity, window.contentScrollViewer.RenderTransform.Value, "the content must end in place");
            Check.True(window.contentScrollViewer.RenderTransform is TranslateTransform, "the content only moves");
            Check.True(window.contentScrollViewer.CacheMode == null, "no picture may be kept at rest");

            window.OpenSettingsWindow();
            Pump(420);
            var settings = window.SettingsPopupWindow;
            Check.Equal(1.0, settings.settingsRootBorder!.Opacity);
            Check.Equal(Matrix.Identity, settings.settingsRootBorder.RenderTransform.Value);
            Check.True(settings.settingsScrollViewer.CacheMode == null);

            window.MinimizeWithAnimation();
            Pump(300);
            Check.Equal(WindowState.Minimized, window.WindowState);
            window.WindowState = WindowState.Normal;
            Pump(420);
            Check.Equal(1.0, window.rootBorder.Opacity, "restoring must bring the window back");
        }
        finally { window.Close(); }
    }

    private static void RespectsWindowsSetting()
    {
        using var audio = TestAudio.WithoutMicrophone();
        var window = new MainWindow(audio);
        try
        {
            window.Show();
            Pump(100);
            UiMotion.EnabledForTesting = false;

            window.btnStateToggle.Tag = "Muted";
            Check.Equal(1.0, Part<Border>(window.btnStateToggle, "mutedLens").Opacity, "a template change must be immediate");
            Check.Equal(0.0, Part<Line>(window.btnStateToggle, "slash").StrokeDashOffset);
            window.OpenSettingsWindow();
            Check.Equal(1.0, window.SettingsPopupWindow.settingsRootBorder!.Opacity, "a window must be there at once");
            window.CloseSettingsWindow();
            Check.True(!window.SettingsPopupWindow.IsVisible, "and gone at once");
            window.SetLightMode(true);
            Check.Equal(Visibility.Collapsed, window.themeTransitionOverlay!.Visibility, "no theme crossfade");
            window.MinimizeWithAnimation();
            Check.Equal(WindowState.Minimized, window.WindowState);
            window.WindowState = WindowState.Normal;
            Check.Equal(1.0, window.rootBorder!.Opacity);
            window.ApplyUpdateVisualState(UpdatePhase.Checking, "", "", -1, "...", showBanner: true);
            Check.True(!window.dotTitleUpdate!.HasAnimatedProperties && !window.updateBannerIconRot!.HasAnimatedProperties, "nothing may loop");

            window.btnStateToggle.Tag = "Muted";
            UiMotion.EnabledForTesting = true; // switching it back on works without a restart
            window.btnStateToggle.Tag = "Active";
            Check.True(Part<Border>(window.btnStateToggle, "mutedLens").HasAnimatedProperties);
        }
        finally
        {
            UiMotion.EnabledForTesting = true;
            window.Close();
        }
    }

    private static void MuteButtonAnimatesBothWays()
    {
        using var audio = TestAudio.WithoutMicrophone();
        var window = new MainWindow(audio);
        try
        {
            window.Show();
            window.btnStateToggle.Tag = "Active";
            Pump(300);
            var button = window.btnStateToggle;
            var lens = Part<Border>(button, "mutedLens");
            var icon = Part<AppIcon>(button, "mutedIcon");
            var slash = Part<Line>(button, "slash");
            var ring = Part<Ellipse>(button, "heroRippleRing");
            double hidden = slash.StrokeDashOffset;
            Check.True(hidden > 10 && slash.Opacity == 0 && lens.Opacity == 0 && icon.Opacity == 0, $"live: no red, no slash (offset {hidden}, slash {slash.Opacity}, lens {lens.Opacity}, icon {icon.Opacity})");

            foreach (string state in new[] { "Muted", "Active" })
            {
                button.Tag = state;
                double finalOpacity = state == "Muted" ? 1.0 : 0.0, finalOffset = state == "Muted" ? 0.0 : hidden;
                var drawn = new List<double>(); var rings = new List<double>();
                var red = Watch(() => { drawn.Add(slash.StrokeDashOffset); rings.Add(ring.Opacity); return lens.Opacity; }, 400);
                Check.True(red.Any(v => Between(v, 0.05, 0.95)), state + ": the color must fade");
                Check.True(drawn.Any(v => Between(v, 0.5, hidden - 0.5)), state + ": the slash must be drawn or retracted");
                Check.True(rings.Max() > 0.1, state + ": the ring must show");
                Check.Equal(finalOpacity, lens.Opacity);
                Check.Equal(finalOpacity, icon.Opacity);
                Check.Equal(finalOffset, slash.StrokeDashOffset);
                Check.Equal(0.0, ring.Opacity);
            }
        }
        finally { window.Close(); }
    }

    private static OsdWindow Popup() => (OsdWindow)typeof(OsdWindow).GetField("_instance",
        System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null)!;

    private static void PopupChangesSmoothly()
    {
        Color red = Theme.Dark.RedText, live = Theme.Dark.Text;
        var context = System.Threading.SynchronizationContext.Current;
        System.Threading.SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext()); // as in the app
        try
        {
            OsdWindow.HideOsd();
            OsdWindow.ShowOsd(true, 1.5);
            var popup = Popup();
            Check.Equal(1.0, popup.pathMuted.Opacity, "a new popup shows its state from the first frame");
            Check.Equal(0.0, popup.muteSlash.StrokeDashOffset);
            Check.Equal(red, ((SolidColorBrush)popup.borderPanel.BorderBrush).Color);
            Pump(350);
            Check.Equal(1.0, popup.panelHost.Opacity);

            OsdWindow.ShowOsd(false, 0.4);
            Check.Equal("ACTIVE", popup.tbStatus.Text);
            Color Border() => ((SolidColorBrush)popup.borderPanel.BorderBrush).Color;
            PumpUntil(() => popup.muteSlash.StrokeDashOffset > 0.5 && popup.pathMuted.Opacity > 0.01, "the slash must retract while the icon fades");
            Check.True(Border() != red && Border() != live, "the color must be on its way");
            Check.Equal(1.0, popup.panelHost.Opacity, "the popup itself must not blink");
            PumpUntil(() => Border() == live && popup.pathMuted.Opacity == 0.0, "it must arrive");
            PumpUntil(() => !popup.IsVisible, "and it still goes away on its own");
        }
        finally
        {
            OsdWindow.CloseOsd();
            System.Threading.SynchronizationContext.SetSynchronizationContext(context);
        }
    }

    private static void ReopeningContinues()
    {
        using var audio = TestAudio.WithoutMicrophone();
        var window = new MainWindow(audio);
        try
        {
            window.Show();
            window.OpenSettingsWindow();
            Pump(400);
            var settings = window.SettingsPopupWindow;
            window.CloseSettingsWindow();
            PumpUntil(() => Between(settings.settingsRootBorder!.Opacity, 0.2, 0.95), "must fade out");
            double atReopen = settings.settingsRootBorder!.Opacity;
            window.OpenSettingsWindow();
            var after = Watch(() => settings.settingsRootBorder.Opacity, 350);
            Check.True(after.Min() >= atReopen - 0.15, $"must not jump back to invisible (reopened at {atReopen:F2}, fell to {after.Min():F2})");
            Check.True(settings.IsVisible && settings.IsSettingsOpen && settings.settingsRootBorder.Opacity == 1.0, "must end fully open");
        }
        finally { window.Close(); }
    }

    private static void MenuAndWindowTurnAround()
    {
        using var audio = TestAudio.WithoutMicrophone();
        var window = new MainWindow(audio);
        try
        {
            window.Show();
            window.BtnAppMenu_Click(window.btnAppMenu!, new RoutedEventArgs());
            Pump(300);
            window.BtnAppMenu_Click(window.btnAppMenu!, new RoutedEventArgs());
            Check.True(window.popupAppMenu!.IsOpen, "still leaving");
            PumpUntil(() => window.borderAppMenu!.Opacity < 0.95, "must fade out");
            window.BtnAppMenu_Click(window.btnAppMenu!, new RoutedEventArgs());
            Pump(300);
            Check.True(window.popupAppMenu.IsOpen && window.borderAppMenu!.Opacity == 1.0, "a click while it leaves must bring it back");
            window.popupAppMenu.IsOpen = false;

            window.MinimizeWithAnimation();
            PumpUntil(() => window.rootBorder!.Opacity < 0.95, "must fade out");
            window.CancelMinimize();
            Pump(300);
            Check.Equal(WindowState.Normal, window.WindowState);
            Check.Equal(1.0, window.rootBorder!.Opacity);
        }
        finally { window.Close(); }
    }

    private static void ThemeChangeDoesNotJump()
    {
        using var audio = TestAudio.WithoutMicrophone();
        var window = new MainWindow(audio);
        try
        {
            window.Show();
            window.OpenSettingsWindow();
            Pump(400);
            var settings = window.SettingsPopupWindow;
            byte[] mainBefore = Picture(window.rootBorder!), settingsBefore = Picture(settings.settingsRootBorder!);
            window.SetLightMode(true);
            // Only the see-through line around the window, about 0.5%, may differ.
            Check.True(Changed(mainBefore, Picture(window.rootBorder!)) < 0.01, "the main window must not jump");
            Check.True(Changed(settingsBefore, Picture(settings.settingsRootBorder!)) < 0.01, "the Settings window must not jump");
            Pump(500);
            Check.True(Changed(mainBefore, Picture(window.rootBorder!)) > 0.5, "and then the new colors must be there");
            Check.True(window.themeTransitionOverlay!.Fill == null && settings.settingsThemeOverlay!.Fill == null, "the pictures must be freed");
        }
        finally { window.Close(); }
    }

    private static byte[] Picture(FrameworkElement element)
    {
        int width = (int)Math.Ceiling(element.ActualWidth), height = (int)Math.Ceiling(element.ActualHeight);
        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(element);
        var pixels = new byte[width * height * 4];
        bitmap.CopyPixels(pixels, width * 4, 0);
        return pixels;
    }

    /// <summary>The share of color values that are clearly different.</summary>
    private static double Changed(byte[] before, byte[] after) =>
        before.Length == after.Length ? before.Zip(after).Count(p => Math.Abs(p.First - p.Second) > 12) / (double)before.Length : 1.0;

    private static void ThreeTimings()
    {
        var timings = typeof(UiMotion).GetFields(System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)
            .Where(f => f.FieldType == typeof(Duration)).Select(f => ((Duration)f.GetValue(null)!).TimeSpan.TotalMilliseconds).OrderBy(x => x).ToArray();
        Check.Equal("120,180,260", string.Join(",", timings));
        foreach (string name in new[] { "MainWindow", "SettingsWindow", "OsdWindow", "TrayMenu" })
        {
            using var reader = new System.IO.StreamReader(typeof(MainWindow).Assembly.GetManifestResourceStream($"MicMute.{name}.xaml")!);
            string xaml = reader.ReadToEnd();
            Check.True(!xaml.Contains("Storyboard") && !xaml.Contains("KeyTime"), name + " must not define its own timings");
        }
    }

    private static void InterruptionIsSafe()
    {
        var target = new TranslateTransform();
        int first = 0, second = 0;
        UiMotion.To(target, TranslateTransform.XProperty, 100, UiMotion.Normal, finished: () => first++);
        double interruptedAt = 0;
        PumpUntil(() => { interruptedAt = target.X; return Between(interruptedAt, 1, 99); }, "must move");
        UiMotion.To(target, TranslateTransform.XProperty, 0, UiMotion.Normal, finished: () => second++);
        List<double> frames = Watch(() => target.X, 400);
        Check.True(frames[0] >= interruptedAt - 1, $"must continue from where it was: {interruptedAt:F0}, then {frames[0]:F0}");
        Check.Equal(0, first, "the interrupted animation must not finish later");
        Check.Equal(1, second);
        Check.Equal(0.0, target.X);
        Check.True(!target.HasAnimatedProperties, "no clock may be left running");
    }

    private static void ClosingToTray()
    {
        using var audio = TestAudio.WithoutMicrophone();
        var window = new MainWindow(audio);
        try
        {
            window.Show();
            Pump(100);
            window.HideToTray();
            Check.True(window.IsVisible, "it fades first");
            Pump(300);
            Check.True(!window.IsVisible, "then hides");
            window.PlayOpenFromTrayAnimation();
            Pump(400);
            Check.True(window.IsVisible && window.rootBorder!.Opacity == 1.0);
        }
        finally { window.Close(); }
    }
}
