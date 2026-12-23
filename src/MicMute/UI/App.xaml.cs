using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Forms;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Win32;

namespace MicMute;

public partial class App : System.Windows.Application
{
    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    private static extern bool DestroyIcon(IntPtr handle);

    [DllImport("shell32.dll", SetLastError = true)]
    private static extern int SetCurrentProcessExplicitAppUserModelID([MarshalAs(UnmanagedType.LPWStr)] string AppID);

    internal class LiquidGlassContextMenu : ContextMenuStrip
    {
        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        private const int DWMWCP_ROUND = 2;

        private bool _isLightMode;
        public bool IsLightMode => _isLightMode;

        public void RefreshTheme()
        {
            try { _isLightMode = SettingsManager.Load().LightMode; } catch (Exception ex) { DiagnosticLogger.LogWarning("Failed to load LightMode setting for theme: " + ex.Message); }
        }

        public LiquidGlassContextMenu()
        {
            DoubleBuffered = true;
            ShowImageMargin = false;
            ShowCheckMargin = false;
            CanOverflow = false;
            Padding = new Padding(0, 4, 0, 4);
            DropShadowEnabled = true;
            RefreshTheme();
        }

        public override System.Drawing.Size GetPreferredSize(System.Drawing.Size proposedSize)
        {
            System.Drawing.Size size = base.GetPreferredSize(proposedSize);
            // Clean 192px rectangle with breathing room for shortcut hints and divider gap above Quit
            return new System.Drawing.Size(Math.Max(size.Width, 192), Math.Max(size.Height, 104));
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ClassStyle |= 0x00020000; // CS_DROPSHADOW
                return cp;
            }
        }

        protected override void OnOpening(CancelEventArgs e)
        {
            RefreshTheme();
            base.OnOpening(e);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ApplyWindowRounding();
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (Visible)
            {
                ApplyWindowRounding();
            }
        }

        private void ApplyWindowRounding()
        {
            if (Handle != IntPtr.Zero)
            {
                try
                {
                    int preference = DWMWCP_ROUND;
                    DwmSetWindowAttribute(Handle, DWMWA_WINDOW_CORNER_PREFERENCE, ref preference, sizeof(int));
                }
                catch { }
            }
        }
    }

    internal class LiquidGlassMenuRenderer : ToolStripProfessionalRenderer
    {
        private static Theme GetTheme(ToolStrip? toolStrip) =>
            Theme.Of((toolStrip as LiquidGlassContextMenu)?.IsLightMode ?? SettingsManager.Load().LightMode);

        public LiquidGlassMenuRenderer(LiquidGlassContextMenu? menu = null)
            : base(new LiquidGlassColorTable(() => GetTheme(menu)))
        {
            RoundedEdges = true;
        }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            if (e.ToolStrip == null) return;
            Theme theme = GetTheme(e.ToolStrip);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            e.Graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
            e.Graphics.Clear(Theme.ForTray(theme.Card));

            // Clean divider line centered in the margin gap above Quit so hover pills never touch it
            for (int i = 1; i < e.ToolStrip.Items.Count; i++)
            {
                if (string.Equals(e.ToolStrip.Items[i].Text, "Quit", StringComparison.Ordinal))
                {
                    ToolStripItem prevItem = e.ToolStrip.Items[i - 1];
                    ToolStripItem quitItem = e.ToolStrip.Items[i];
                    if (prevItem.Bounds.Bottom > 0 && quitItem.Bounds.Top > prevItem.Bounds.Bottom)
                    {
                        float dividerY = (prevItem.Bounds.Bottom + quitItem.Bounds.Top) / 2f;
                        using Pen dividerPen = new Pen(Theme.ForTray(theme.Line), 1f);
                        e.Graphics.DrawLine(dividerPen, 12f, dividerY, Math.Max(12f, e.ToolStrip.Width - 12f), dividerY);
                    }
                    break;
                }
            }
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            if (e.ToolStrip == null) return;
            using Pen pen = new Pen(Theme.ForTray(GetTheme(e.ToolStrip).Frame), 1f);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            e.Graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
            RectangleF rect = new RectangleF(0.5f, 0.5f, e.ToolStrip.Width - 1f, e.ToolStrip.Height - 1f);
            using GraphicsPath path = CreateRoundedRectanglePath(rect, 8f);
            e.Graphics.DrawPath(pen, path);
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (e.Item == null) return;

            if (e.Item.Selected && e.Item.Enabled)
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                e.Graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
                Theme theme = GetTheme(e.ToolStrip);
                bool isQuit = string.Equals(e.Item.Text, "Quit", StringComparison.Ordinal);
                Color hoverColor = Theme.ForTray(isQuit ? theme.RedSoft : theme.Hover);
                using SolidBrush brush = new SolidBrush(hoverColor);

                // Smooth rounded pill across the full width of the item section
                const float marginX = 4.5f;
                const float marginY = 1.2f;
                float width = e.Item.Width - (marginX * 2f);
                float height = e.Item.Height - (marginY * 2f);
                if (width > 0 && height > 0)
                {
                    RectangleF rect = new RectangleF(marginX, marginY, width, height);
                    using GraphicsPath path = CreateRoundedRectanglePath(rect, 6f);
                    e.Graphics.FillPath(brush, path);
                }
            }
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            if (e.Item == null || string.IsNullOrEmpty(e.Text)) return; // called again, without text, for an unused shortcut column
            Theme theme = GetTheme(e.ToolStrip);
            bool isQuit = string.Equals(e.Item.Text, "Quit", StringComparison.Ordinal);
            bool isQuitHover = isQuit && e.Item.Selected && e.Item.Enabled;

            Color textColor = Theme.ForTray(isQuitHover ? theme.RedText : theme.Text);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            e.Graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
            e.Graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias; // true letter shapes, as in the windows

            Font font = e.TextFont ?? e.Item.Font;

            const int iconSize = 16;
            bool isMuted = string.Equals(e.Item.Text, "Unmute Mic", StringComparison.Ordinal);
            IconKind icon = isQuit ? IconKind.Quit : string.Equals(e.Item.Text, "Open App", StringComparison.Ordinal) ? IconKind.Window : IconKind.Microphone;
            e.Graphics.DrawImageUnscaled(MenuIcon(iconSize, icon, isMuted || isQuitHover ? theme.RedText : theme.Text, theme.Card, slashed: isMuted), 13, (e.Item.Height - iconSize) / 2);

            // Render label and optional right-aligned shortcut hint
            int leftOnMenu = 38;
            int rightMargin = 14;
            string mainText = e.Text ?? string.Empty;
            float hintReserved = 0;

            if (e.Item.Tag is string hint && !string.IsNullOrEmpty(hint) && !string.Equals(hint, "None", StringComparison.Ordinal))
            {
                using Font hintFont = new Font(font.FontFamily, font.Size * 0.9f, font.Style, font.Unit);
                float mainWidth = MeasureText(e.Graphics, mainText, font);
                float hintWidth = MeasureText(e.Graphics, hint, hintFont);
                if (leftOnMenu + mainWidth + 8 + hintWidth <= e.Item.Width - rightMargin)
                {
                    hintReserved = hintWidth + 8;
                    DrawText(e.Graphics, hint, hintFont, Theme.ForTray(theme.SoftText), e.Item.Width - rightMargin - hintWidth, hintWidth + 1, e.Item.Height);
                }
            }

            DrawText(e.Graphics, mainText, font, textColor, leftOnMenu, e.Item.Width - leftOnMenu - rightMargin - hintReserved, e.Item.Height);
        }

        private static readonly StringFormat MenuTextFormat = new StringFormat(StringFormat.GenericTypographic)
        {
            FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.MeasureTrailingSpaces,
            Trimming = StringTrimming.EllipsisCharacter
        };

        internal static float MeasureText(Graphics g, string text, Font font) => g.MeasureString(text, font, 10_000, MenuTextFormat).Width;

        /// <summary>Draws one line, vertically centered, with the letters standing exactly on a pixel row.</summary>
        private static void DrawText(Graphics g, string text, Font font, Color color, float x, float width, int itemHeight)
        {
            System.Drawing.FontFamily family = font.FontFamily;
            float unit = font.Size / family.GetEmHeight(font.Style);
            float ascent = family.GetCellAscent(font.Style) * unit;
            float height = ascent + family.GetCellDescent(font.Style) * unit;
            float top = MathF.Round((itemHeight - height) / 2f + ascent) - ascent;
            using var brush = new SolidBrush(color);
            g.DrawString(text, font, brush, new RectangleF(x, top, Math.Max(0, width), height + 2), MenuTextFormat);
        }

        // The menu is drawn again on every mouse movement; there are only a few different icons.
        private static readonly Dictionary<(IconKind, System.Windows.Media.Color, bool), Bitmap> MenuIcons = new();

        private static Bitmap MenuIcon(int size, IconKind kind, System.Windows.Media.Color color, System.Windows.Media.Color background, bool slashed)
        {
            if (!MenuIcons.TryGetValue((kind, color, slashed), out Bitmap? icon))
                MenuIcons[(kind, color, slashed)] = icon = IconShapes.RenderMenuIcon(size, kind, color, background, slashed);
            return icon;
        }

        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e)
        {
            // Suppress default image margin
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            // Suppress separator
        }
    }

    private class LiquidGlassColorTable : ProfessionalColorTable
    {
        private readonly Func<Theme> _theme;

        public LiquidGlassColorTable(Func<Theme> theme) => _theme = theme;

        private Color BgWindow => Theme.ForTray(_theme().Card);
        private Color Border => Theme.ForTray(_theme().Frame);

        public override Color ToolStripDropDownBackground => BgWindow;
        public override Color MenuBorder => Border;
        public override Color MenuItemBorder => Color.Transparent;
        public override Color MenuItemSelected => Color.Transparent;
        public override Color MenuItemSelectedGradientBegin => Color.Transparent;
        public override Color MenuItemSelectedGradientEnd => Color.Transparent;
        public override Color MenuItemPressedGradientBegin => Color.Transparent;
        public override Color MenuItemPressedGradientEnd => Color.Transparent;
        public override Color ImageMarginGradientBegin => BgWindow;
        public override Color ImageMarginGradientEnd => BgWindow;
        public override Color ImageMarginGradientMiddle => BgWindow;
    }

    private static AppInstanceMutex? _mutex;
    // One instance per signed-in user, so two people sharing a PC can each run MicMute.
    private const string MutexName = "Local\\MicMuteAppMutex_7FA5D9E0-9E11-40EA-B368-C8E649F56A49";
    private NotifyIcon? _notifyIcon;
    private ToolStripMenuItem? _trayMuteMenuItem;
    private Font? _trayMenuFont;
    private AudioController? _audioController;
    private MainWindow? _mainWindow;

    [DllImport("user32.dll", EntryPoint = "FindWindow", SetLastError = true)]
    private static extern IntPtr FindWindow(string? lpClassName, string? lpWindowName);

    private int _cachedTrayIconSize;
    private Icon? _trayIconMuted;
    private IntPtr _hIconMuted = IntPtr.Zero;
    private Icon? _trayIconActiveDark;
    private IntPtr _hIconActiveDark = IntPtr.Zero;
    private Icon? _trayIconActiveLight;
    private IntPtr _hIconActiveLight = IntPtr.Zero;
    internal static string? UpdatedFromVersion { get; private set; }
    internal static bool UpdateFailed { get; private set; }

    [STAThread]
    public static void Main(string[] args)
    {
        if (UpdateManager.TryHandleUpdaterArguments(args))
        {
            return;
        }

        // Enable Per-Monitor V2 DPI awareness before any UI/window handle is created
        // (matching <ApplicationHighDpiMode>PerMonitorV2</ApplicationHighDpiMode> with custom Main).
        try
        {
            System.Windows.Forms.Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        }
        catch { }

        if (UpdateManager.TryGetCleanupDirectory(args, out string cleanupDir))
        {
            UpdateManager.ScheduleCleanupDirectory(cleanupDir);
        }

        if (UpdateManager.TryGetUpdatedFromVersion(args, out string updatedFrom))
        {
            UpdatedFromVersion = updatedFrom;
        }
        UpdateFailed = UiBehavior.HasArgument(args, UpdateManager.UpdateFailedFlag);

        if (UiBehavior.TryGetParentProcessId(args, out int parentId))
        {
            try
            {
                if (!UiBehavior.WaitForParentExit(parentId, TimeSpan.FromSeconds(30)))
                {
                    System.Windows.MessageBox.Show("The previous MicMute instance has not finished closing. Please try again.", "MicMute restart");
                    return;
                }
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show("Could not wait for the previous MicMute instance: " + ex.Message, "MicMute restart");
                return;
            }
        }

        System.Windows.Forms.Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        System.Windows.Forms.Application.ThreadException += (s, ev) =>
        {
            DiagnosticLogger.LogError("Unhandled tray menu error", ev.Exception);
        };

        AppDomain.CurrentDomain.UnhandledException += (s, ev) =>
        {
            DiagnosticLogger.LogError("Unhandled background error", ev.ExceptionObject as Exception);
        };

        try
        {
            App app = new App();
            app.DispatcherUnhandledException += (s, ev) => ev.Handled = app.TryRecover(ev.Exception);
            app.Run();
        }
        catch (Exception ex)
        {
            DiagnosticLogger.LogError("MicMute stopped because of an error", ex);
            string log = Path.Combine(SettingsManager.GetDataFolderPath(), DiagnosticLogger.ErrorFileName);
            System.Windows.MessageBox.Show($"MicMute stopped because of an error:\n{ex.Message}\n\nDetails: {log}", "MicMute");
        }
    }

    private readonly ErrorBudget _errorBudget = new(maximum: 5, window: TimeSpan.FromMinutes(1));

    /// <summary>
    /// One failed click or animation must not take the mute shortcut down with it. Errors that keep coming
    /// still stop the app, with a message, instead of leaving it half working.
    /// </summary>
    private bool TryRecover(Exception exception)
    {
        DiagnosticLogger.LogError("Unhandled UI error", exception);
        if (_mainWindow == null || !_errorBudget.TrySpend(Environment.TickCount64)) return false;
        try { _mainWindow.ShowTemporaryStatus("Something failed, but MicMute is still running. Details are in " + DiagnosticLogger.ErrorFileName + "."); }
        catch { return false; }
        return true;
    }

    private const int HWND_BROADCAST = 0xFFFF;

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Auto)]
    private static extern int RegisterWindowMessage(string lpString);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Auto)]
    private static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    private static readonly int WM_SHOWME = RegisterWindowMessage("MICMUTE_SHOW_WINDOW_MSG_7FA5D9E0");

    protected override void OnStartup(StartupEventArgs e)
    {
        DiagnosticLogger.Initialize(e.Args);

        _mutex = AppInstanceMutex.TryAcquire(MutexName);
        if (_mutex == null)
        {
            if (DiagnosticLogger.IsEnabled)
            {
                DiagnosticLogger.LogWarning("MicMute is already running. Quit it from the tray before starting a diagnostic session.");
            }
            IntPtr existingHwnd = FindWindow(null, "Mic Mute");
            if (existingHwnd != IntPtr.Zero)
            {
                PostMessage(existingHwnd, (uint)WM_SHOWME, IntPtr.Zero, IntPtr.Zero);
            }
            else
            {
                PostMessage((IntPtr)HWND_BROADCAST, (uint)WM_SHOWME, IntPtr.Zero, IntPtr.Zero);
            }
            if (DiagnosticLogger.IsEnabled)
                System.Windows.MessageBox.Show("MicMute is already running. Quit it from the tray, then start diagnostics again.", "MicMute diagnostics");
            Environment.Exit(0);
            return;
        }

        // Draw the small windows on the CPU. With the graphics card, WPF loads the full display driver into the
        // app (about 100 MB while hidden) and copies every frame back anyway, because the windows are transparent.
        System.Windows.Media.RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;

        try
        {
            SetCurrentProcessExplicitAppUserModelID("MicMute"); // also the name Windows shows on notifications
        }
        catch { }

        base.OnStartup(e);
        base.ShutdownMode = ShutdownMode.OnExplicitShutdown;

        AppSettings appSettings = SettingsManager.Load();
        AdminManager.SetRunAsAdmin(appSettings.RunAsAdmin);
        if (appSettings.RunAsAdmin && !AdminManager.IsRunningAsAdmin() && !UiBehavior.TryGetParentProcessId(e.Args, out _))
        {
            _mutex.Dispose();
            _mutex = null;
            if (AdminManager.RestartAsAdmin(
                showWindow: !UiBehavior.ShouldStartMinimized(appSettings.StartMinimized, e.Args),
                keepMicState: UiBehavior.HasArgument(e.Args, UpdateManager.KeepMicStateFlag)))
            {
                Environment.Exit(0);
                return;
            }
            _mutex = AppInstanceMutex.TryAcquire(MutexName);
            if (_mutex == null)
            {
                Environment.Exit(0);
                return;
            }
        }

        // Preload the OSD after elevation check to avoid creating an HWND during restart.
        OsdWindow.WarmUp();
        StartupManager.SetStartup(appSettings.RunOnStartup, appSettings.RunAsAdmin);
        _audioController = new AudioController
        {
            SyncAllMicrophones = appSettings.SyncAllMicrophones,
            LockMuteState = appSettings.LockMuteState
        };
        _audioController.MuteStateChanged += AudioController_MuteStateChanged;
        _audioController.SetTargetDevice(appSettings.SelectedDeviceId);
        if (UiBehavior.StartupMuteRequest(appSettings.StartupMuteMode, e.Args) is bool startMuted)
        {
            _audioController.SetMute(startMuted, showOsd: false);
        }
        InitializeTrayIcon();

        if (DiagnosticLogger.IsEnabled)
        {
            DiagnosticLogger.LogAudio($"Active capture endpoint: '{_audioController.CurrentDeviceName}' (Muted: {_audioController.IsMuted})");
            DiagnosticLogger.LogInfo($"Shortcut configured: {appSettings.Hotkey} (Modifiers: {appSettings.HotkeyModifiers})");
        }

        _mainWindow = new MainWindow(_audioController);
        _mainWindow.TaskbarCreated += MainWindow_TaskbarCreated;
        _mainWindow.TaskbarColorsChanged += (_, _) => UpdateTrayIconState();
        _mainWindow.UpdateFound += MainWindow_UpdateFound;
        _mainWindow.ShortcutBlocked += MainWindow_ShortcutBlocked;
        if (!UiBehavior.ShouldStartMinimized(appSettings.StartMinimized, e.Args))
        {
            WindowFade.Present(_mainWindow);
            _mainWindow.WindowState = WindowState.Normal;
            _mainWindow.Activate();
            _mainWindow.Focus();
            var handle = new WindowInteropHelper(_mainWindow).Handle;
            if (handle != IntPtr.Zero)
            {
                ShowWindow(handle, 9); // SW_RESTORE
                SetForegroundWindow(handle);
            }
        }
        else
        {
            _mainWindow.Visibility = Visibility.Hidden;
        }
        _mainWindow.Closing += MainWindow_Closing;
        _mainWindow.IsVisibleChanged += (_, _) => ScheduleMemoryRelease();
        _mainWindow.StateChanged += (_, _) => ScheduleMemoryRelease();
        ScheduleMemoryRelease();
    }

    private DispatcherTimer? _memoryReleaseTimer;
    private bool IsMainWindowAway => _mainWindow is { } window && (!window.IsVisible || window.WindowState == WindowState.Minimized);

    /// <summary>
    /// Building the windows leaves about 15 MB of garbage that .NET would keep, because an idle app never
    /// triggers a collection. Hand it back to Windows once the app has settled in the tray or the taskbar.
    /// </summary>
    private void ScheduleMemoryRelease()
    {
        _memoryReleaseTimer?.Stop();
        if (!IsMainWindowAway) return;
        _memoryReleaseTimer ??= new DispatcherTimer(TimeSpan.FromSeconds(8), DispatcherPriority.ApplicationIdle, (_, _) =>
        {
            _memoryReleaseTimer!.Stop();
            if (IsMainWindowAway)
            {
                System.Threading.Tasks.Task.Run(() => GC.Collect(2, GCCollectionMode.Aggressive, blocking: true, compacting: true));
            }
        }, Dispatcher);
        _memoryReleaseTimer.Start();
    }

    private string? _announcedUpdate;

    /// <summary>Updates are never installed on their own, so tell a user who only sees the tray icon.</summary>
    private void MainWindow_UpdateFound(object? sender, string version)
    {
        if (_notifyIcon == null || _mainWindow?.IsVisible != false || _announcedUpdate == version) return;
        _announcedUpdate = version;
        Notify($"MicMute v{version} is available", "Click to see the update. Nothing is installed until you agree.", ToolTipIcon.Info, () => _mainWindow.OfferPendingUpdate());
    }

    private void MainWindow_ShortcutBlocked(object? sender, EventArgs e) =>
        Notify("Your mute shortcut does not work here",
            "This window runs as administrator, so Windows hides your key presses from MicMute. Click to change that in Settings.",
            ToolTipIcon.Warning, () => _mainWindow?.ShowAdminSetting());

    private Action? _notificationClicked;

    private void Notify(string title, string text, ToolTipIcon icon, Action clicked)
    {
        _notificationClicked = clicked;
        _notifyIcon?.ShowBalloonTip(10_000, title, text, icon);
    }

    private void MainWindow_TaskbarCreated(object? sender, EventArgs e)
    {
        if (_notifyIcon != null)
        {
            _notifyIcon.Visible = false;
            _notifyIcon.Visible = true;
            UpdateTrayIconState();
        }
    }

    private void InitializeTrayIcon()
    {
        _notifyIcon = new NotifyIcon
        {
            Text = "Mic Mute",
            Visible = true
        };
        _notifyIcon.BalloonTipClicked += (_, _) =>
        {
            ShowWindow();
            _notificationClicked?.Invoke();
        };
        _notifyIcon.MouseClick += (_, e) =>
        {
            if (e.Button == System.Windows.Forms.MouseButtons.Left)
            {
                ShowWindow();
            }
        };
        LiquidGlassContextMenu contextMenuStrip = new LiquidGlassContextMenu();
        contextMenuStrip.Renderer = new LiquidGlassMenuRenderer(contextMenuStrip);
        _trayMenuFont?.Dispose();
        _trayMenuFont = AppFont.CreateTrayFont(AppFont.Normal * contextMenuStrip.DeviceDpi / 96.0);
        contextMenuStrip.Font = _trayMenuFont;

        ToolStripMenuItem value = new ToolStripMenuItem("Mute Mic", null, delegate
        {
            _audioController?.ToggleMute();
        })
        {
            AutoSize = false,
            Size = new System.Drawing.Size(192, 29),
            Margin = new Padding(0, 1, 0, 1),
            Padding = new Padding(0)
        };
        _trayMuteMenuItem = value;

        ToolStripMenuItem value2 = new ToolStripMenuItem("Open App", null, delegate
        {
            ShowWindow();
        })
        {
            AutoSize = false,
            Size = new System.Drawing.Size(192, 29),
            Margin = new Padding(0, 1, 0, 1),
            Padding = new Padding(0)
        };

        ToolStripMenuItem value3 = new ToolStripMenuItem("Quit", null, delegate
        {
            ExitApp();
        })
        {
            AutoSize = false,
            Size = new System.Drawing.Size(192, 29),
            Margin = new Padding(0, 7, 0, 1),
            Padding = new Padding(0)
        };

        contextMenuStrip.Items.Add(value);
        contextMenuStrip.Items.Add(value2);
        contextMenuStrip.Items.Add(value3);
        contextMenuStrip.Opening += delegate
        {
            SyncTrayMuteMenuItem(_audioController?.IsMuted ?? false);
        };
        _notifyIcon.ContextMenuStrip = contextMenuStrip;
        UpdateTrayIcon(_audioController?.IsMuted ?? false);
    }

    private void SyncTrayMuteMenuItem(bool isMuted)
    {
        if (_trayMuteMenuItem == null)
        {
            return;
        }
        _trayMuteMenuItem.Text = isMuted ? "Unmute Mic" : "Mute Mic";
        AppSettings settings = SettingsManager.Load();
        _trayMuteMenuItem.Tag = UiBehavior.FormatHotkeyText(settings.Hotkey, settings.HotkeyModifiers, compact: true);
    }

    private void UpdateTrayIcon(bool isMuted)
    {
        SyncTrayMuteMenuItem(isMuted);
        if (_notifyIcon == null)
        {
            return;
        }
        string text = _audioController?.CurrentDeviceName ?? "No microphone";
        string text2 = string.IsNullOrEmpty(_audioController?.CurrentDeviceId) ? "NO MICROPHONE" : isMuted ? "MUTED" : "ACTIVE";
        string tooltip = UiBehavior.LimitTooltip("Mic Mute (" + text2 + ")\nDevice: " + text);
        if (!string.Equals(_notifyIcon.Text, tooltip, StringComparison.Ordinal))
        {
            _notifyIcon.Text = tooltip;
        }
        try
        {
            int size = Math.Max(16, SystemInformation.SmallIconSize.Width);
            if (_cachedTrayIconSize != size)
            {
                DisposeCachedTrayIcons();
                _cachedTrayIconSize = size;
            }

            Icon? icon = GetOrCreateCachedTrayIcon(size, isMuted, IsTaskbarLight());
            if (icon != null && !ReferenceEquals(_notifyIcon.Icon, icon))
            {
                _notifyIcon.Icon = icon;
            }
        }
        catch (Exception ex)
        {
            DiagnosticLogger.LogError("UpdateTrayIcon failed", ex);
        }
    }

    private Icon? GetOrCreateCachedTrayIcon(int size, bool isMuted, bool lightTaskbar)
    {
        if (isMuted)
        {
            if (_trayIconMuted == null)
                (_trayIconMuted, _hIconMuted) = CreateTrayIcon(size, isMuted: true, lightTaskbar: false);
            return _trayIconMuted;
        }
        if (lightTaskbar)
        {
            if (_trayIconActiveLight == null)
                (_trayIconActiveLight, _hIconActiveLight) = CreateTrayIcon(size, isMuted: false, lightTaskbar: true);
            return _trayIconActiveLight;
        }
        if (_trayIconActiveDark == null)
            (_trayIconActiveDark, _hIconActiveDark) = CreateTrayIcon(size, isMuted: false, lightTaskbar: false);
        return _trayIconActiveDark;
    }

    private static (Icon Icon, IntPtr Handle) CreateTrayIcon(int size, bool isMuted, bool lightTaskbar)
    {
        using Bitmap bitmap = IconShapes.RenderTrayIcon(size, isMuted, lightTaskbar);
        IntPtr handle = bitmap.GetHicon();
        return (Icon.FromHandle(handle), handle);
    }

    /// <summary>The taskbar has its own light or dark setting in Windows, whatever MicMute's theme is.</summary>
    private static bool IsTaskbarLight()
    {
        using RegistryKey? colors = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return colors?.GetValue("SystemUsesLightTheme") is int light && light != 0;
    }

    private void DisposeCachedTrayIcons()
    {
        if (_notifyIcon != null) _notifyIcon.Icon = null;

        _trayIconMuted?.Dispose();
        _trayIconMuted = null;
        if (_hIconMuted != IntPtr.Zero) { DestroyIcon(_hIconMuted); _hIconMuted = IntPtr.Zero; }

        _trayIconActiveDark?.Dispose();
        _trayIconActiveDark = null;
        if (_hIconActiveDark != IntPtr.Zero) { DestroyIcon(_hIconActiveDark); _hIconActiveDark = IntPtr.Zero; }

        _trayIconActiveLight?.Dispose();
        _trayIconActiveLight = null;
        if (_hIconActiveLight != IntPtr.Zero) { DestroyIcon(_hIconActiveLight); _hIconActiveLight = IntPtr.Zero; }
    }

    public void UpdateTrayIconState()
    {
        UpdateTrayIcon(_audioController?.IsMuted ?? false);
    }

    private static GraphicsPath CreateRoundedRectanglePath(RectangleF rect, float radius)
    {
        GraphicsPath path = new GraphicsPath();
        float d = radius * 2f;
        if (d > rect.Width) d = rect.Width;
        if (d > rect.Height) d = rect.Height;
        if (d <= 0f)
        {
            if (rect.Width > 0f && rect.Height > 0f)
            {
                path.AddRectangle(rect);
            }
            return path;
        }
        path.AddArc(rect.X, rect.Y, d, d, 180f, 90f);
        path.AddArc(rect.Right - d, rect.Y, d, d, 270f, 90f);
        path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0f, 90f);
        path.AddArc(rect.X, rect.Bottom - d, d, d, 90f, 90f);
        path.CloseFigure();
        return path;
    }

    private void AudioController_MuteStateChanged(object? sender, MuteStateChangedEventArgs e)
    {
        DiagnosticLogger.LogAudio($"Event: MuteStateChanged -> {(e.IsMuted ? "MUTED [Chill Red]" : "LIVE [Active]")}");
        if (Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished) return;
        Dispatcher.BeginInvoke((Action)delegate
        {
            if (!Dispatcher.HasShutdownStarted) UpdateTrayIcon(e.IsMuted);
        });
    }

    private void ShowWindow()
    {
        if (_mainWindow != null)
        {
            bool wasHiddenOrMinimized = !_mainWindow.IsVisible || _mainWindow.WindowState == WindowState.Minimized;

            if (wasHiddenOrMinimized)
            {
                _mainWindow.PlayOpenFromTrayAnimation();
            }
            else
            {
                _mainWindow.CancelMinimize();
                _mainWindow.Activate();
                _mainWindow.Focus();
                var handle = new WindowInteropHelper(_mainWindow).Handle;
                if (handle != IntPtr.Zero)
                {
                    SetForegroundWindow(handle);
                }
            }
        }
    }

    private void MainWindow_Closing(object? sender, CancelEventArgs e)
    {
        e.Cancel = true;
        _mainWindow?.HideToTray();
    }

    private void Teardown()
    {
        _memoryReleaseTimer?.Stop();
        try { SettingsManager.Flush(); }
        catch (Exception ex) { DiagnosticLogger.LogError("SettingsManager.Flush failed during teardown", ex); }

        try
        {
            if (_notifyIcon != null)
            {
                _notifyIcon.Visible = false;
                _notifyIcon.Icon = null;
                _notifyIcon.ContextMenuStrip?.Dispose();
                _notifyIcon.Dispose();
                _notifyIcon = null;
            }
            _trayMuteMenuItem = null;
            _trayMenuFont?.Dispose();
            _trayMenuFont = null;
        }
        catch (Exception ex) { DiagnosticLogger.LogError("NotifyIcon disposal failed during teardown", ex); }

        try
        {
            DisposeCachedTrayIcons();
        }
        catch (Exception ex) { DiagnosticLogger.LogError("Tray icon handle destruction failed during teardown", ex); }

        try
        {
            if (_mainWindow != null)
            {
                _mainWindow.TaskbarCreated -= MainWindow_TaskbarCreated;
                _mainWindow.UpdateFound -= MainWindow_UpdateFound;
                _mainWindow.Closing -= MainWindow_Closing;
                _mainWindow.Close();
                _mainWindow = null;
            }
        }
        catch (Exception ex) { DiagnosticLogger.LogError("MainWindow close failed during teardown", ex); }

        try { OsdWindow.CloseOsd(); }
        catch (Exception ex) { DiagnosticLogger.LogError("OsdWindow.CloseOsd failed during teardown", ex); }

        try { AudioFeedback.Dispose(); }
        catch (Exception ex) { DiagnosticLogger.LogError("AudioFeedback.Dispose failed during teardown", ex); }

        try
        {
            if (_audioController != null)
            {
                _audioController.MuteStateChanged -= AudioController_MuteStateChanged;
                _audioController.Dispose();
                _audioController = null;
            }
        }
        catch (Exception ex) { DiagnosticLogger.LogError("AudioController disposal failed during teardown", ex); }

        try { SettingsManager.Dispose(); }
        catch (Exception ex) { DiagnosticLogger.LogError("SettingsManager.Dispose failed during teardown", ex); }

        try
        {
            _mutex?.Dispose();
            _mutex = null;
        }
        catch (Exception ex) { DiagnosticLogger.LogError("Mutex disposal failed during teardown", ex); }
    }

    internal void RequestExitForUpdate()
    {
        ExitApp();
    }

    private void ExitApp()
    {
        Teardown();
        Environment.Exit(0);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        Teardown();
        base.OnExit(e);
    }
}
