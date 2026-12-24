using System;
using System.ComponentModel;
using System.Drawing;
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

    private static AppInstanceMutex? _mutex;
    // One instance per signed-in user, so two people sharing a PC can each run MicMute.
    private const string MutexName = "Local\\MicMuteAppMutex_7FA5D9E0-9E11-40EA-B368-C8E649F56A49";
    private NotifyIcon? _notifyIcon;
    private TrayMenu? _trayMenu;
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
            if (e.Button == System.Windows.Forms.MouseButtons.Left) ShowWindow();
            else if (e.Button == System.Windows.Forms.MouseButtons.Right) OpenTrayMenu();
        };
        UpdateTrayIcon(_audioController?.IsMuted ?? false);
    }

    private void OpenTrayMenu()
    {
        if (_mainWindow == null) return;
        _trayMenu ??= new TrayMenu(_mainWindow.Resources, () => _audioController?.ToggleMute(), ShowWindow, ExitApp);
        UpdateTrayMenu(_audioController?.IsMuted ?? false);
        _trayMenu.OpenAtPointer(Theme.Of(SettingsManager.Load().LightMode));
    }

    private void UpdateTrayMenu(bool isMuted)
    {
        AppSettings settings = SettingsManager.Load();
        _trayMenu?.ShowState(isMuted, UiBehavior.FormatHotkeyText(settings.Hotkey, settings.HotkeyModifiers, compact: true));
    }

    private void UpdateTrayIcon(bool isMuted)
    {
        UpdateTrayMenu(isMuted);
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
                _notifyIcon.Dispose();
                _notifyIcon = null;
            }
            _trayMenu?.Close();
            _trayMenu = null;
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
