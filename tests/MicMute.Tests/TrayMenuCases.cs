using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace MicMute.Tests;

/// <summary>The menu of the tray icon.</summary>
internal static class TrayMenuCases
{
    public static void Run(Action<string, Action> test)
    {
        test("tray menu: it has the app's own text, rows and colors in both themes", LooksLikeTheApp);
        test("tray menu: it shows the state of the microphone and any shortcut in full", ShowsTheState);
        test("tray menu: an entry closes the menu and does its work once", EntriesWork);
        test("tray menu: Escape and a click elsewhere close it without doing anything", ClosesOnItsOwn);
        test("tray menu: the arrow keys start at the top every time and go round in circles", ArrowKeysWork);
        test("tray menu: it opens at the pointer, inside the screen and beside the taskbar", OpensAtThePointer);
    }

    private static void WithMenu(Action<MainWindow, TrayMenu, List<string>> action)
    {
        using var audio = TestAudio.WithoutMicrophone();
        var window = new MainWindow(audio);
        var chosen = new List<string>();
        var menu = new TrayMenu(window.Resources, () => chosen.Add("mute"), () => chosen.Add("open"), () => chosen.Add("quit")) { ShowActivated = false, Left = -5000, Top = 0 };
        try { action(window, menu, chosen); }
        finally
        {
            menu.Close();
            window.Close();
        }
    }

    private static IEnumerable<DependencyObject> All(DependencyObject root)
    {
        yield return root;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            foreach (DependencyObject child in All(VisualTreeHelper.GetChild(root, i))) yield return child;
    }

    private static Color ColorOf(Brush? brush) => ((SolidColorBrush)brush!).Color;

    private static void LooksLikeTheApp() => WithMenu((window, menu, _) =>
    {
        AppSettings before = SettingsManager.Load();
        try
        {
            menu.ShowState(isMuted: false, "Insert");
            menu.Show();
            menu.UpdateLayout();
            foreach (bool light in new[] { true, false, true }) // while it is open, too
            {
                window.cbLightMode.IsChecked = light;
                menu.UpdateLayout();
                Theme theme = Theme.Of(light);
                string name = light ? "light" : "dark";
                Check.Equal(theme.Text, ColorOf(menu.MuteText.Foreground), name + ": text");
                Check.Equal(theme.SoftText, ColorOf(menu.ShortcutText.Foreground), name + ": shortcut");
                Check.Equal(theme.Button, ColorOf(menu.ShortcutBadge.Background), name + ": badge");
                Check.True(All(menu).OfType<Border>().Any(b => b.BorderThickness.Left == 1 && ColorOf(b.Background) == theme.Card && ColorOf(b.BorderBrush) == theme.Line), name + ": card");
            }

            object row = window.FindResource("AppDropdownItemButtonStyle");
            foreach (Button button in new[] { menu.MuteButton, menu.OpenButton, menu.QuitButton })
            {
                Check.True(ReferenceEquals(row, button.Style), "the rows of the menu in the title bar");
                Check.True(!string.IsNullOrEmpty(System.Windows.Automation.AutomationProperties.GetName(button)), "screen readers need a name");
            }
            Check.Equal(TextHintingMode.Animated, TextOptions.GetTextHintingMode(menu), "true letter shapes, for everything in the window");
            foreach (TextBlock text in All(menu).OfType<TextBlock>())
            {
                Check.True(text.FontFamily.Source.Contains("Figtree", StringComparison.Ordinal), text.Text + ": typeface");
                Check.True(text.FontSize == AppFont.Normal || text.FontSize == AppFont.Small, $"{text.Text}: size {text.FontSize}");
                Check.Equal(TextFormattingMode.Ideal, TextOptions.GetTextFormattingMode(text));
                Check.Equal(TextRenderingMode.Grayscale, TextOptions.GetTextRenderingMode(text), "no colored edges");
            }
        }
        finally
        {
            window.cbLightMode.IsChecked = before.LightMode;
            SettingsManager.Save(before);
        }
    });

    private static void ShowsTheState() => WithMenu((window, menu, _) =>
    {
        double Width(bool isMuted, string shortcut)
        {
            menu.ShowState(isMuted, shortcut);
            menu.UpdateLayout();
            return menu.ActualWidth;
        }
        menu.Show();
        double plain = Width(false, "");
        Check.Equal(Visibility.Collapsed, menu.ShortcutBadge.Visibility, "no empty badge");
        Check.Equal("Mute Mic", menu.MuteText.Text);
        Check.True(!menu.MuteIcon.IsSlashed);
        Check.Equal(plain, Width(false, "Insert"), "short shortcuts have room");

        double wide = Width(true, "Ctrl+Alt+Shift+Win+PageDown");
        Check.Equal("Unmute Mic", menu.MuteText.Text);
        Check.Equal("Unmute Mic", System.Windows.Automation.AutomationProperties.GetName(menu.MuteButton));
        Check.True(menu.MuteIcon.IsSlashed);
        Check.Equal(ColorOf((Brush)window.FindResource("RedTextBrush")), ColorOf(menu.MuteIcon.Brush), "red means muted");
        Check.True(wide > plain, "a long shortcut widens the menu");
        Rect label = menu.MuteText.TransformToVisual(menu).TransformBounds(new Rect(menu.MuteText.RenderSize));
        Rect badge = menu.ShortcutBadge.TransformToVisual(menu).TransformBounds(new Rect(menu.ShortcutBadge.RenderSize));
        Check.True(label.Right <= badge.Left && menu.ShortcutText.ActualWidth <= menu.ShortcutBadge.ActualWidth, "nothing overlaps");
    });

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));

    private static void EntriesWork() => WithMenu((_, menu, chosen) =>
    {
        foreach (var (button, name) in new[] { (menu.MuteButton, "mute"), (menu.OpenButton, "open"), (menu.QuitButton, "quit") })
        {
            chosen.Clear();
            menu.OpenAtPointer(Theme.Dark);
            Check.True(menu.IsOpen && menu.IsVisible, "open");
            Click(button);
            Check.True(!menu.IsOpen, "closed at once");
            Check.Equal(name, string.Join(",", chosen));
        }
    });

    private static void Press(TrayMenu menu, Key key) => menu.RaiseEvent(
        new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(menu)!, 0, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent });

    private static void ArrowKeysWork() => WithMenu((_, menu, _) =>
    {
        object? Selected(params Key[] keys)
        {
            menu.OpenAtPointer(Theme.Dark);
            Check.True(FocusManager.GetFocusedElement(menu) is not Button, "nothing is selected at first");
            foreach (Key key in keys) Press(menu, key);
            object? selected = FocusManager.GetFocusedElement(menu);
            menu.Dismiss();
            return selected;
        }
        for (int i = 0; i < 2; i++) // the second time must not remember the first
        {
            Check.True(ReferenceEquals(menu.MuteButton, Selected(Key.Down)), "Down");
            Check.True(ReferenceEquals(menu.OpenButton, Selected(Key.Down, Key.Down)), "Down, Down");
            Check.True(ReferenceEquals(menu.MuteButton, Selected(Key.Down, Key.Down, Key.Down, Key.Down)), "round in a circle");
            Check.True(ReferenceEquals(menu.QuitButton, Selected(Key.Up)), "Up");
            Check.True(ReferenceEquals(menu.OpenButton, Selected(Key.End, Key.Up)), "End, Up");
            Check.True(ReferenceEquals(menu.MuteButton, Selected(Key.End, Key.Home)), "Home");
        }
    });

    private static void ClosesOnItsOwn() => WithMenu((_, menu, chosen) =>
    {
        menu.OpenAtPointer(Theme.Dark);
        Press(menu, Key.Escape);
        Check.True(!menu.IsOpen, "Escape");

        menu.OpenAtPointer(Theme.Dark);
        typeof(Window).GetMethod("OnDeactivated", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(menu, new object[] { EventArgs.Empty });
        Check.True(!menu.IsOpen, "a click elsewhere");
        Check.Equal(0, chosen.Count);

        menu.OpenAtPointer(Theme.Light); // again while it may still be fading out
        Check.True(menu.IsOpen && menu.IsVisible);
        menu.Dismiss();
    });

    private static void OpensAtThePointer()
    {
        var size = new PixelSize(198, 120);
        var screen = new PixelRect(0, 0, 1920, 1032); // the taskbar takes the last 48 rows
        PixelRect At(PixelRect area, int x, int y) => UiBehavior.CalculateTrayMenuPosition(area, x, y, size);

        Check.Equal(new PixelRect(1500, 780, 198, 120), At(screen, 1500, 900), "from the hidden icons: upward from the pointer");
        Check.Equal(new PixelRect(1500, 906, 198, 120), At(screen, 1500, 1056), "from the taskbar: above it");
        Check.Equal(new PixelRect(1702, 906, 198, 120), At(screen, 1900, 1056), "to the left where there is no room to the right");
        Check.Equal(new PixelRect(1000, 54, 198, 120), At(new PixelRect(0, 48, 1920, 1032), 1000, 20), "below a taskbar at the top");
        Check.Equal(new PixelRect(-1700, 906, 198, 120), At(new PixelRect(-1920, 0, 1920, 1032), -1700, 1060), "on a second screen to the left");
        foreach (int x in new[] { -50, 0, 960, 1919, 2500 })
            foreach (int y in new[] { -50, 0, 60, 500, 1079, 2000 })
            {
                PixelRect menu = At(screen, x, y);
                Check.True(menu.Left >= 0 && menu.Top >= 0 && menu.Left + menu.Width <= 1920 && menu.Top + menu.Height <= 1032, $"outside the screen for a pointer at {x}, {y}: {menu}");
            }
    }
}
