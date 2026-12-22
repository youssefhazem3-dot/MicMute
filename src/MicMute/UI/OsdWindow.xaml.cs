using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;

namespace MicMute;

public partial class OsdWindow : Window
{
    private static OsdWindow? _instance;
    private static CancellationTokenSource? _cts;
    private static int _activeSequenceId;

    private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_NOMOVE = 0x0002;
    private const uint SWP_NOACTIVATE = 0x0010;
    private const uint SWP_FRAMECHANGED = 0x0020;
    private const uint SWP_SHOWWINDOW = 0x0040;
    private const uint SWP_NOOWNERZORDER = 0x0200;

    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_TOPMOST = 0x00000008;
    private const int WS_EX_TRANSPARENT = 0x00000020;
    private const int WS_EX_TOOLWINDOW = 0x00000080;
    private const int WS_EX_NOACTIVATE = 0x08000000;
    private const int WM_MOUSEACTIVATE = 0x0021;
    private const int MA_NOACTIVATE = 3;

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    internal Grid panelHost = null!;
    internal Border panelShadow = null!;
    internal Border borderPanel = null!;
    internal ScaleTransform? panelScaleTransform;
    internal Grid pathActive = null!;
    internal Grid pathMuted = null!;
    internal TextBlock tbStatus = null!;
    internal DropShadowEffect? osdShadow;
    internal System.Windows.Shapes.Path activeGlyph = null!;
    internal System.Windows.Shapes.Path mutedGlyph = null!;
    internal System.Windows.Shapes.Line muteSlash = null!;
    internal System.Windows.Shapes.Line? muteSlashBg;
    // Own, changeable brushes, so the colors can fade when the state changes on screen.
    private readonly SolidColorBrush _textBrush = new(Colors.White);
    private readonly SolidColorBrush _borderBrush = new(Colors.White);
    private readonly SolidColorBrush _backgroundBrush = new(BrushDarkActiveBackground.Color);
    private bool _contentLoaded;
    private bool _lightMode;
    private bool _isMuted;
    private HwndSource? _hwndSource;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtr", SetLastError = true)]
    private static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "GetWindowLong", SetLastError = true)]
    private static extern int GetWindowLong32(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtr", SetLastError = true)]
    private static extern IntPtr SetWindowLongPtr64(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    [DllImport("user32.dll", EntryPoint = "SetWindowLong", SetLastError = true)]
    private static extern int SetWindowLong32(IntPtr hWnd, int nIndex, int dwNewLong);

    private static IntPtr GetWindowLong(IntPtr hWnd, int nIndex)
    {
        if (IntPtr.Size == 8)
        {
            return GetWindowLongPtr64(hWnd, nIndex);
        }
        return new IntPtr(GetWindowLong32(hWnd, nIndex));
    }

    private static IntPtr SetWindowLong(IntPtr hWnd, int nIndex, IntPtr dwNewLong)
    {
        if (IntPtr.Size == 8)
        {
            return SetWindowLongPtr64(hWnd, nIndex, dwNewLong);
        }
        return new IntPtr(SetWindowLong32(hWnd, nIndex, dwNewLong.ToInt32()));
    }

    public OsdWindow()
    {
        InitializeComponent();
    }

    public void InitializeComponent()
    {
        if (_contentLoaded) return;
        _contentLoaded = true;

        Window? root = null;
        using (Stream? stream = typeof(OsdWindow).Assembly.GetManifestResourceStream("MicMute.OsdWindow.xaml"))
        {
            if (stream != null)
            {
                using (StreamReader sr = new StreamReader(stream))
                {
                    string xaml = sr.ReadToEnd();
                    xaml = System.Text.RegularExpressions.Regex.Replace(xaml, @"\s+x:Class=""[^""]+""", "");
                    root = (Window)XamlReader.Parse(xaml);

                    this.Resources = root.Resources;
                    this.Width = root.Width;
                    this.Height = root.Height;
                    this.WindowStyle = root.WindowStyle;
                    this.AllowsTransparency = root.AllowsTransparency;
                    this.Background = root.Background;
                    this.ResizeMode = root.ResizeMode;
                    this.ShowInTaskbar = root.ShowInTaskbar;
                    this.Topmost = root.Topmost;
                    this.ShowActivated = root.ShowActivated;
                    this.WindowStartupLocation = root.WindowStartupLocation;
                    this.SnapsToDevicePixels = root.SnapsToDevicePixels;
                    this.UseLayoutRounding = root.UseLayoutRounding;
                    this.FontWeight = root.FontWeight;
                    TextOptions.SetTextFormattingMode(this, TextOptions.GetTextFormattingMode(root));
                    TextOptions.SetTextRenderingMode(this, TextOptions.GetTextRenderingMode(root));
                    TextOptions.SetTextHintingMode(this, TextOptions.GetTextHintingMode(root));
                    RenderOptions.SetEdgeMode(this, RenderOptions.GetEdgeMode(root));

                    panelHost = (Grid)root.FindName("panelHost");
                    panelShadow = (Border)root.FindName("panelShadow");
                    borderPanel = (Border)root.FindName("borderPanel");
                    panelScaleTransform = root.FindName("panelScaleTransform") as ScaleTransform;
                    pathActive = (Grid)root.FindName("pathActive");
                    pathMuted = (Grid)root.FindName("pathMuted");
                    tbStatus = (TextBlock)root.FindName("tbStatus");
                    activeGlyph = (System.Windows.Shapes.Path)root.FindName("activeGlyph");
                    mutedGlyph = (System.Windows.Shapes.Path)root.FindName("mutedGlyph");
                    muteSlash = (System.Windows.Shapes.Line)root.FindName("muteSlash");
                    muteSlashBg = root.FindName("muteSlashBg") as System.Windows.Shapes.Line;
                    if (borderPanel != null)
                    {
                        osdShadow = panelShadow.Effect as DropShadowEffect;
                        borderPanel.BorderBrush = _borderBrush;
                        borderPanel.Background = _backgroundBrush;
                        tbStatus.Foreground = _textBrush;
                        UiMotion.EnableCache(panelHost, this);
                    }

                    var content = root.Content;
                    root.Content = null;
                    root.Resources = new ResourceDictionary();
                    this.Content = content;
                    try { root.Close(); } catch { }
                }
            }
        }
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        UiMotion.EnableCache(panelHost, this);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        IntPtr handle = new WindowInteropHelper(this).Handle;
        long exStyle = GetWindowLong(handle, GWL_EXSTYLE).ToInt64();
        exStyle |= WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TRANSPARENT;
        SetWindowLong(handle, GWL_EXSTYLE, new IntPtr(exStyle));
        SetWindowPos(handle, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_NOOWNERZORDER | SWP_FRAMECHANGED);

        _hwndSource = HwndSource.FromHwnd(handle);
        _hwndSource?.AddHook(WndProc);
    }

    protected override void OnClosed(EventArgs e)
    {
        if (_hwndSource != null)
        {
            _hwndSource.RemoveHook(WndProc);
            _hwndSource = null;
        }
        ResetOverlayAnimations();
        UiMotion.ClearCache(panelHost);
        if (ReferenceEquals(_instance, this))
        {
            _instance = null;
        }
        base.OnClosed(e);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_MOUSEACTIVATE)
        {
            handled = true;
            return new IntPtr(MA_NOACTIVATE);
        }
        return IntPtr.Zero;
    }

    public static void WarmUp()
    {
        try
        {
            var appDispatcher = System.Windows.Application.Current?.Dispatcher;
            if (appDispatcher != null && !appDispatcher.CheckAccess())
            {
                appDispatcher.Invoke(WarmUp);
                return;
            }
            if (_instance == null)
            {
                _instance = new OsdWindow();
                new WindowInteropHelper(_instance).EnsureHandle();
                UiMotion.EnableCache(_instance.panelHost, _instance);
                _instance.Opacity = 0;
                _instance.Show();
                _instance.UpdateLayout();
                _instance.Hide();
            }
        }
        catch
        {
            // Expected: may fail during early startup before the Application object is ready.
        }
    }

    public static void ShowOsd(bool isMuted, double durationSeconds)
    {
        var dispatcher = System.Windows.Application.Current?.Dispatcher ?? _instance?.Dispatcher;
        if (dispatcher != null && !dispatcher.CheckAccess())
        {
            dispatcher.BeginInvoke(() => ShowOsd(isMuted, durationSeconds));
            return;
        }

        int sequenceId = Interlocked.Increment(ref _activeSequenceId);

        CancellationTokenSource? previousCts = _cts;
        _cts = null;
        try
        {
            previousCts?.Cancel();
        }
        catch (Exception ex) { DiagnosticLogger.LogError("Error cancelling previous OSD token", ex); }

        if (_instance == null)
        {
            _instance = new OsdWindow();
        }

        // While the last popup is still visible, even fading out, the new state grows out of it.
        bool onScreen = _instance.IsVisible && _instance.Opacity > 0.05 && _instance.panelHost.Opacity > 0.05;
        _instance.Opacity = 0.96;

        AppSettings settings = SettingsManager.Load();
        _instance.ApplyThemeCore(settings.LightMode, refreshState: false);
        _instance.UpdateState(isMuted, animate: onScreen);
        UiMotion.EnableCache(_instance.panelHost, _instance);
        if (!onScreen)
        {
            UiMotion.Stop(_instance.panelHost, UIElement.OpacityProperty, 0.0);
            UiMotion.Stop(_instance.panelScaleTransform, ScaleTransform.ScaleXProperty, EntranceScale);
            UiMotion.Stop(_instance.panelScaleTransform, ScaleTransform.ScaleYProperty, EntranceScale);
        }

        IntPtr handle = new WindowInteropHelper(_instance).EnsureHandle();

        bool wasWindowVisible = _instance.IsVisible;
        _instance.PositionOnActiveScreen(handle, settings.OsdPosition, showNative: wasWindowVisible);

        if (!wasWindowVisible)
        {
            WindowFade.Present(_instance);
            SetWindowPos(handle, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_NOOWNERZORDER | SWP_SHOWWINDOW);
        }

        _instance.AnimatePanelEntrance(sequenceId, deferClockStart: !wasWindowVisible);

        double safeDuration = double.IsFinite(durationSeconds)
            ? Math.Clamp(durationSeconds, UiBehavior.MinimumOsdDuration, UiBehavior.MaximumOsdDuration)
            : UiBehavior.MinimumOsdDuration;
        var currentCts = new CancellationTokenSource();
        _cts = currentCts;
        _ = _instance.BeginFadeSequenceAsync(safeDuration, sequenceId, currentCts);
    }

    /// <summary>
    /// Immediately cancels any active fade sequence and hides the OSD window.
    /// Called when the user disables OSD or the application exits.
    /// </summary>
    public static void HideOsd()
    {
        var dispatcher = System.Windows.Application.Current?.Dispatcher ?? _instance?.Dispatcher;
        if (dispatcher != null && !dispatcher.CheckAccess())
        {
            dispatcher.BeginInvoke(() => HideOsd());
            return;
        }

        try
        {
            Interlocked.Increment(ref _activeSequenceId);
            if (_cts != null)
            {
                try { _cts.Cancel(); } catch (Exception ex) { DiagnosticLogger.LogError("Error cancelling OSD token", ex); }
                _cts = null;
            }
            if (_instance != null)
            {
                _instance.ResetOverlayAnimations();
                _instance.Opacity = 0.0;
                _instance.Hide();
            }
        }
        catch (Exception ex)
        {
            DiagnosticLogger.LogError("HideOsd error", ex);
        }
    }

    /// <summary>
    /// Closes and releases the shared OSD window instance on application exit.
    /// </summary>
    public static void CloseOsd()
    {
        var dispatcher = System.Windows.Application.Current?.Dispatcher ?? _instance?.Dispatcher;
        if (dispatcher != null && !dispatcher.CheckAccess())
        {
            dispatcher.Invoke(CloseOsd);
            return;
        }

        HideOsd();
        try
        {
            if (_instance != null)
            {
                _instance.Close();
                _instance = null;
            }
        }
        catch (Exception ex)
        {
            DiagnosticLogger.LogError("CloseOsd error", ex);
        }
    }

    private void PositionOnActiveScreen(IntPtr handle, string? osdPosition, bool showNative)
    {
        uint showFlag = showNative ? SWP_SHOWWINDOW : 0u;
        try
        {
            System.Windows.Forms.Screen? screen = null;
            IntPtr fg = GetForegroundWindow();
            if (fg != IntPtr.Zero && fg != handle)
            {
                try
                {
                    screen = System.Windows.Forms.Screen.FromHandle(fg);
                }
                catch
                {
                    screen = null;
                }
            }

            if (screen == null)
            {
                try
                {
                    screen = System.Windows.Forms.Screen.FromPoint(System.Windows.Forms.Cursor.Position);
                }
                catch
                {
                    screen = null;
                }
            }

            screen ??= System.Windows.Forms.Screen.PrimaryScreen;
            if (screen == null) return;
            string normalizedPosition = SettingsCodec.NormalizeOsdPosition(osdPosition);
            var bounds = normalizedPosition == "Center" ? screen.Bounds : screen.WorkingArea;
            DpiScale dpi = VisualTreeHelper.GetDpi(this);
            double scaleX = dpi.DpiScaleX > 0 ? dpi.DpiScaleX : 1.0;
            double scaleY = dpi.DpiScaleY > 0 ? dpi.DpiScaleY : 1.0;
            int width = (int)Math.Round((this.Width > 0 ? this.Width : 180.0) * scaleX);
            int height = (int)Math.Round((this.Height > 0 ? this.Height : 180.0) * scaleY);
            if (GetWindowRect(handle, out RECT nativeRect))
            {
                int curW = nativeRect.Right - nativeRect.Left;
                int curH = nativeRect.Bottom - nativeRect.Top;
                if (curW > 0 && curH > 0)
                {
                    width = curW;
                    height = curH;
                }
            }
            var size = new PixelSize(width, height);
            PixelRect target = UiBehavior.CalculateOsdPositionInPixels(new PixelRect(bounds.Left, bounds.Top, bounds.Width, bounds.Height), size, normalizedPosition);

            this.Left = target.Left / scaleX;
            this.Top = target.Top / scaleY;

            SetWindowPos(handle, HWND_TOPMOST, target.Left, target.Top, 0, 0, SWP_NOSIZE | SWP_NOACTIVATE | SWP_NOOWNERZORDER | showFlag);
        }
        catch
        {
            SetWindowPos(handle, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_NOOWNERZORDER | showFlag);
        }
    }

    private const double EntranceScale = 0.90;
    private const double ExitScale = 0.95;

    private static readonly Color ColorMutedText = Color.FromRgb(0xF8, 0x71, 0x71); // Clean standard coral red (#F87171)
    private static readonly Color ColorMutedBorder = Color.FromRgb(0xF8, 0x71, 0x71);
    private static readonly Color ColorMutedGlow = Color.FromRgb(0xEF, 0x44, 0x44);
    private static readonly SolidColorBrush BrushMutedText = CreateFrozenBrush(ColorMutedText);
    private static readonly SolidColorBrush BrushMutedBorder = CreateFrozenBrush(ColorMutedBorder);
    private static readonly SolidColorBrush BrushDarkMutedBackground = CreateFrozenBrush(Color.FromArgb(0xEE, 0x16, 0x11, 0x12));

    private static readonly SolidColorBrush BrushActiveText = CreateFrozenBrush(Colors.White);
    private static readonly SolidColorBrush BrushActiveBorder = CreateFrozenBrush(Colors.White);
    private static readonly SolidColorBrush BrushDarkActiveBackground = CreateFrozenBrush(Color.FromArgb(0xEE, 0x12, 0x14, 0x18));

    private static readonly SolidColorBrush BrushLightActiveBackground = CreateFrozenBrush(Color.FromRgb(0xFF, 0xFF, 0xFF));
    private static readonly SolidColorBrush BrushLightActiveBorder = CreateFrozenBrush(Color.FromRgb(0x12, 0x14, 0x18));
    private static readonly SolidColorBrush BrushLightActiveText = CreateFrozenBrush(Color.FromRgb(0x12, 0x14, 0x18));

    private static readonly SolidColorBrush BrushLightMutedBackground = CreateFrozenBrush(Color.FromRgb(0xFF, 0xFF, 0xFF));
    private static readonly SolidColorBrush BrushLightMutedBorder = CreateFrozenBrush(Color.FromRgb(0xDC, 0x26, 0x26));
    private static readonly SolidColorBrush BrushLightMutedText = CreateFrozenBrush(Color.FromRgb(0xDC, 0x26, 0x26));
    private static readonly SolidColorBrush BrushDarkSlashMask = CreateFrozenBrush(Color.FromArgb(0x90, 0x00, 0x00, 0x00));
    private static readonly SolidColorBrush BrushLightSlashMask = CreateFrozenBrush(Color.FromArgb(0xD8, 0xFF, 0xFF, 0xFF));

    private static SolidColorBrush CreateFrozenBrush(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    public static void UpdateVisibleTheme(bool isLight)
    {
        var dispatcher = System.Windows.Application.Current?.Dispatcher ?? _instance?.Dispatcher;
        if (dispatcher != null && !dispatcher.CheckAccess())
        {
            dispatcher.BeginInvoke(() => UpdateVisibleTheme(isLight));
            return;
        }
        if (_instance?.IsVisible == true) _instance.ApplyTheme(isLight);
    }

    internal void ApplyTheme(bool isLight) => ApplyThemeCore(isLight, refreshState: true);

    private void ApplyThemeCore(bool isLight, bool refreshState)
    {
        _lightMode = isLight;
        activeGlyph.Fill = isLight ? BrushLightActiveText : BrushActiveText;
        mutedGlyph.Fill = isLight ? BrushLightMutedText : BrushMutedText;
        muteSlash.Stroke = isLight ? BrushLightMutedText : BrushMutedText;
        if (muteSlashBg != null)
        {
            muteSlashBg.Stroke = isLight ? BrushLightSlashMask : BrushDarkSlashMask;
        }
        if (refreshState)
        {
            UpdateState(_isMuted);
        }
    }

    private void AnimatePanelEntrance(int sequenceId, bool deferClockStart)
    {
        void StartEntranceClocks()
        {
            if (sequenceId != _activeSequenceId || !IsVisible) return;
            UiMotion.To(panelHost, UIElement.OpacityProperty, 1.0, UiMotion.Normal);
            ScalePanel(1.0, UiMotion.Normal);
        }

        // Let the newly shown window draw its first, still invisible frame before anything moves.
        if (deferClockStart) Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, new Action(StartEntranceClocks));
        else StartEntranceClocks();
    }

    private void ScalePanel(double scale, Duration duration, bool leaving = false)
    {
        UiMotion.To(panelScaleTransform, ScaleTransform.ScaleXProperty, scale, duration, leaving: leaving);
        UiMotion.To(panelScaleTransform, ScaleTransform.ScaleYProperty, scale, duration, leaving: leaving);
    }

    private void ResetOverlayAnimations()
    {
        UiMotion.Stop(panelHost, UIElement.OpacityProperty, 1.0);
        UiMotion.Stop(panelScaleTransform, ScaleTransform.ScaleXProperty, 1.0);
        UiMotion.Stop(panelScaleTransform, ScaleTransform.ScaleYProperty, 1.0);
    }

    /// <summary>
    /// Shows the state. When the popup is already on screen the colors fade and the slash is drawn or
    /// retracted; a popup that just appears shows its final state from the first frame.
    /// </summary>
    private void UpdateState(bool isMuted, bool animate = false)
    {
        _isMuted = isMuted;
        tbStatus.Text = isMuted ? "MUTED" : "ACTIVE";
        Color text = (isMuted ? (_lightMode ? BrushLightMutedText : BrushMutedText) : (_lightMode ? BrushLightActiveText : BrushActiveText)).Color;
        Color border = (isMuted ? (_lightMode ? BrushLightMutedBorder : BrushMutedBorder) : (_lightMode ? BrushLightActiveBorder : BrushActiveBorder)).Color;
        Color background = (isMuted
            ? (_lightMode ? BrushLightMutedBackground : BrushDarkMutedBackground)
            : (_lightMode ? BrushLightActiveBackground : BrushDarkActiveBackground)).Color;
        UiMotion.To(_textBrush, text, UiMotion.Normal, animate);
        UiMotion.To(_borderBrush, border, UiMotion.Normal, animate);
        UiMotion.To(_backgroundBrush, background, UiMotion.Normal, animate);
        UiMotion.To(pathActive, UIElement.OpacityProperty, isMuted ? 0.0 : 1.0, UiMotion.Normal, animate);
        UiMotion.To(pathMuted, UIElement.OpacityProperty, isMuted ? 1.0 : 0.0, UiMotion.Normal, animate);
        Motion.DrawLine(muteSlash, isMuted ? 1.0 : 0.0, animate);
        if (muteSlashBg != null) Motion.DrawLine(muteSlashBg, isMuted ? 1.0 : 0.0, animate);
        if (osdShadow != null)
        {
            // Changed at once: the glow has to be blurred again for every color in between. Its disc is hidden
            // behind the panel and only takes its color so that no edge shines through.
            panelShadow.Background = isMuted
                ? (_lightMode ? BrushLightMutedBackground : BrushDarkMutedBackground)
                : (_lightMode ? BrushLightActiveBackground : BrushDarkActiveBackground);
            osdShadow.Color = isMuted ? (_lightMode ? BrushLightMutedBorder.Color : ColorMutedGlow) : Colors.Black;
            osdShadow.Opacity = isMuted ? (_lightMode ? 0.40 : 0.65) : (_lightMode ? 0.25 : 0.45);
        }
    }

    private async Task BeginFadeSequenceAsync(double durationSeconds, int sequenceId, CancellationTokenSource cts)
    {
        CancellationToken token = cts.Token;
        try
        {
            IntPtr handle = new WindowInteropHelper(this).Handle;

            DateTime endTime = DateTime.UtcNow.AddSeconds(durationSeconds);
            while (DateTime.UtcNow < endTime)
            {
                if (token.IsCancellationRequested || sequenceId != _activeSequenceId)
                {
                    // A newer sequence has taken over or cancellation was requested.
                    // Return without hiding or zeroing opacity so the newer sequence keeps the window displayed.
                    return;
                }

                TimeSpan remaining = endTime - DateTime.UtcNow;
                if (remaining <= TimeSpan.Zero) break;
                TimeSpan chunk = remaining < TimeSpan.FromMilliseconds(500) ? remaining : TimeSpan.FromMilliseconds(500);
                await Task.Delay(chunk, token);

                if (token.IsCancellationRequested || sequenceId != _activeSequenceId)
                {
                    return;
                }

                if (DateTime.UtcNow < endTime)
                {
                    SetWindowPos(handle, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_NOOWNERZORDER);
                }
            }

            if (token.IsCancellationRequested || sequenceId != _activeSequenceId)
            {
                return;
            }

            ScalePanel(ExitScale, UiMotion.Quick, leaving: true);
            UiMotion.To(panelHost, UIElement.OpacityProperty, 0.0, UiMotion.Quick, leaving: true, finished: () =>
            {
                if (sequenceId != _activeSequenceId) return;
                this.Opacity = 0.0;
                Hide();
                ResetOverlayAnimations();
            });
        }
        catch (OperationCanceledException)
        {
            // Do not hide or zero opacity if cancelled because a newer sequence is active.
            // If HideOsd was explicitly called, HideOsd handles hiding directly.
        }
        catch (Exception ex)
        {
            DiagnosticLogger.LogError("OSD fade sequence error", ex);
        }
        finally
        {
            if (ReferenceEquals(_cts, cts))
            {
                _cts = null;
            }
            cts.Dispose();
        }
    }
}
