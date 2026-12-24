using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;

namespace MicMute;

/// <summary>
/// The menu of the tray icon: a small window of the app itself, so it has the app's text, icons and theme. It takes
/// all colors from the main window and is only built when it is opened for the first time.
/// </summary>
internal sealed class TrayMenu : Window
{
    private readonly WindowFade _fade;
    private readonly FrameworkElement _card;
    internal readonly Button MuteButton, OpenButton, QuitButton;
    internal readonly TextBlock MuteText, ShortcutText;
    internal readonly Border ShortcutBadge;
    internal readonly AppIcon MuteIcon;

    public TrayMenu(ResourceDictionary appResources, Action toggleMute, Action openApp, Action quit)
    {
        Resources = appResources;
        Title = "MicMute menu";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.WidthAndHeight;
        WindowStartupLocation = WindowStartupLocation.Manual;
        ShowInTaskbar = false;
        Topmost = true;
        UseLayoutRounding = true;
        FontFamily = AppFont.Family;
        FontWeight = FontWeights.Medium;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
        TextOptions.SetTextRenderingMode(this, TextRenderingMode.Grayscale);
        TextOptions.SetTextHintingMode(this, TextHintingMode.Animated);

        using Stream stream = typeof(TrayMenu).Assembly.GetManifestResourceStream("MicMute.TrayMenu.xaml")
            ?? throw new FileNotFoundException("Embedded TrayMenu.xaml was not found.");
        var frame = (Grid)XamlReader.Load(stream);
        T Find<T>(string name) where T : class => (T)frame.FindName(name);
        _card = Find<Grid>("menuCard");
        MuteButton = Find<Button>("btnTrayMute");
        OpenButton = Find<Button>("btnTrayOpen");
        QuitButton = Find<Button>("btnTrayQuit");
        MuteText = Find<TextBlock>("tbTrayMute");
        MuteIcon = Find<AppIcon>("iconTrayMute");
        ShortcutBadge = Find<Border>("borderTrayShortcut");
        ShortcutText = Find<TextBlock>("tbTrayShortcut");
        Content = frame;
        _fade = new WindowFade(this, frame, _card);

        MuteButton.Click += (_, _) => Choose(toggleMute);
        OpenButton.Click += (_, _) => Choose(openApp);
        QuitButton.Click += (_, _) => Choose(quit);
        Deactivated += (_, _) => Dismiss();
        PreviewKeyDown += (_, e) =>
        {
            e.Handled = true;
            if (e.Key == Key.Escape) Dismiss();
            else if (e.Key is Key.Down or Key.Up or Key.Home or Key.End) SelectWith(e.Key);
            else e.Handled = false;
        };
    }

    /// <summary>The arrow keys go round in circles, as in every menu, and start at the first or last entry.</summary>
    private void SelectWith(Key key)
    {
        Button[] entries = { MuteButton, OpenButton, QuitButton };
        int current = Array.IndexOf(entries, FocusManager.GetFocusedElement(this));
        int next = key switch
        {
            Key.Down => current + 1,
            Key.Up => current < 0 ? entries.Length - 1 : current - 1,
            Key.Home => 0,
            _ => entries.Length - 1
        };
        entries[(next + entries.Length) % entries.Length].Focus();
    }

    /// <summary>True from opening until the user has chosen something or clicked elsewhere.</summary>
    public bool IsOpen { get; private set; }

    /// <param name="shortcut">Shown next to the first entry; empty when there is none.</param>
    public void ShowState(bool isMuted, string shortcut)
    {
        MuteText.Text = isMuted ? "Unmute Mic" : "Mute Mic";
        MuteIcon.IsSlashed = isMuted;
        MuteIcon.SetResourceReference(AppIcon.BrushProperty, isMuted ? "RedTextBrush" : "SoftTextBrush");
        ShortcutText.Text = shortcut;
        ShortcutBadge.Visibility = shortcut.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        System.Windows.Automation.AutomationProperties.SetName(MuteButton, MuteText.Text);
    }

    /// <summary>Opens the menu with a corner at the mouse pointer, inside the screen.</summary>
    public void OpenAtPointer(Theme theme)
    {
        // Quitting is the only entry that takes something away, so its row lights up in red.
        QuitButton.Resources["HoverBrush"] = theme.Brushes["RedSoftBrush"];
        QuitButton.Resources["PressedBrush"] = theme.Brushes["RedSoftHoverBrush"];

        if (IsVisible) Hide(); // still fading out at its old place
        IsOpen = true;
        _card.IsHitTestVisible = true;
        IntPtr handle = new WindowInteropHelper(this).EnsureHandle();
        GetCursorPos(out POINT pointer);
        // First to the right screen, so that the menu gets that screen's scaling, then to its exact place.
        SetWindowPos(handle, HWND_TOPMOST, pointer.X, pointer.Y, 0, 0, SWP_NOSIZE | SWP_NOACTIVATE);
        _fade.Prepare();
        WindowFade.Present(this);
        MoveToPointer(handle, pointer);
        Activate();
        SetForegroundWindow(handle); // without the focus, Windows would not tell the menu about a click elsewhere
        FocusManager.SetFocusedElement(this, null); // nothing is selected yet, whatever was chosen last time
        Keyboard.Focus(this);
        _fade.Show(appearing: true, new Vector(0, 6));
    }

    private void MoveToPointer(IntPtr handle, POINT pointer)
    {
        if (!GetWindowRect(handle, out RECT window)) return;
        DpiScale dpi = VisualTreeHelper.GetDpi(this);
        Thickness shadow = _card.Margin;
        System.Drawing.Rectangle area = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(pointer.X, pointer.Y)).WorkingArea;
        PixelRect card = UiBehavior.CalculateTrayMenuPosition(
            new PixelRect(area.Left, area.Top, area.Width, area.Height), pointer.X, pointer.Y,
            new PixelSize(
                window.Right - window.Left - (int)Math.Round((shadow.Left + shadow.Right) * dpi.DpiScaleX),
                window.Bottom - window.Top - (int)Math.Round((shadow.Top + shadow.Bottom) * dpi.DpiScaleY)));
        SetWindowPos(handle, HWND_TOPMOST,
            card.Left - (int)Math.Round(shadow.Left * dpi.DpiScaleX), card.Top - (int)Math.Round(shadow.Top * dpi.DpiScaleY),
            0, 0, SWP_NOSIZE | SWP_NOACTIVATE);
    }

    private void Choose(Action action)
    {
        Dismiss();
        action();
    }

    internal void Dismiss()
    {
        if (!IsOpen) return;
        IsOpen = false;
        _card.IsHitTestVisible = false; // no second click while it fades
        _fade.Hide(() =>
        {
            Hide();
            _fade.Reset();
        });
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        IntPtr handle = new WindowInteropHelper(this).Handle;
        SetWindowLong(handle, GWL_EXSTYLE, new IntPtr(GetWindowLong(handle, GWL_EXSTYLE).ToInt64() | WS_EX_TOOLWINDOW)); // not in Alt+Tab
    }

    private const int GWL_EXSTYLE = -20;
    private const long WS_EX_TOOLWINDOW = 0x00000080;
    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_NOACTIVATE = 0x0010;
    private static readonly IntPtr HWND_TOPMOST = new(-1);

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X; public int Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left; public int Top; public int Right; public int Bottom; }

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out POINT point);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr window, out RECT rect);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr window);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLong(IntPtr window, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern IntPtr SetWindowLong(IntPtr window, int index, IntPtr value);
}
