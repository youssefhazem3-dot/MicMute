using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Forms;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace MicMute;

public partial class MainWindow : Window
{
    private readonly AudioController _audioController;
    private HotkeyManager? _hotkeyManager;
    private bool _isRecordingHotkey;
    private bool _isUpdatingDeviceList;
    private bool _isInitialized;
    private bool _isUpdatingOsdTextFromSlider;
    private bool _isUpdatingSoundVolumeTextFromSlider;
    private bool _contentLoaded;
    private bool _isReloadingSettings;
    private bool _isDisposed;
    private readonly DispatcherDebouncer _deviceRefreshDebouncer;
    private readonly DispatcherDebouncer _statusDebouncer;
    private readonly DispatcherDebouncer _volumeAudioDebouncer;
    private readonly LatestRefreshCoordinator<List<AudioDevice>> _deviceRefreshCoordinator;
    private readonly double _preferredWidth;
    private double _currentUiScale = 1.0;
    internal double CurrentUiScale => _currentUiScale;
    private bool _hasInitialCentered;
    private double? _osdDurationBeforeEdit;
    private int? _soundVolumeBeforeEdit;
    private int _themeTransitionVersion;
    private static Dictionary<string, object>? _cachedLightTheme;
    private static Dictionary<string, object>? _cachedDarkTheme;
    private int _updateCheckInFlight;
    private volatile bool _manualCheckRequested;
    private bool _isProgrammaticBoundsUpdate;
    private UpdatePhase _updatePhase = UpdatePhase.Idle;
    internal UpdatePhase CurrentUpdatePhase => _updatePhase;
    private UpdateInfo? _pendingUpdateInfo;
    private CancellationTokenSource? _updateCts;
    private DispatcherTimer? _periodicUpdateTimer;

    public event EventHandler? TaskbarCreated;
    /// <summary>Raised with the new version when an automatic check finds an update.</summary>
    public event EventHandler<string>? UpdateFound;

    internal System.Windows.Controls.Button btnStateToggle = null!;
    internal TextBlock tbStatusText = null!;
    internal Border? borderStatusCapsule;
    internal System.Windows.Shapes.Ellipse? dotStatus;
    internal System.Windows.Shapes.Ellipse? dotGlowHalo;
    internal System.Windows.Controls.Button? btnTitleTheme;
    internal System.Windows.Shapes.Path? pathTitleTheme;
    internal System.Windows.Shapes.Path? titleBarIcon;
    internal System.Windows.Controls.Button? btnAppMenu;
    internal RotateTransform? appMenuChevronRot;
    internal System.Windows.Controls.Primitives.Popup? popupAppMenu;
    internal Border? borderAppMenu;
    internal TranslateTransform? appMenuTranslate;
    internal System.Windows.Controls.Button? btnMenuStartupState;
    internal Border? borderMenuStartupBadge;
    internal TextBlock? tbMenuStartupBadge;
    internal System.Windows.Controls.Button? btnMenuSyncAllMics;
    internal Border? borderMenuSyncBadge;
    internal TextBlock? tbMenuSyncBadge;
    internal System.Windows.Controls.Button? btnMenuLockMute;
    internal Border? borderMenuLockBadge;
    internal TextBlock? tbMenuLockBadge;
    internal System.Windows.Controls.Button? btnMenuCheckUpdates;
    internal TextBlock? tbMenuCheckUpdates;
    internal Border? borderMenuUpdateBadge;
    internal TextBlock? tbMenuUpdateBadge;
    internal RotateTransform? menuUpdateIconRot;
    internal TextBlock? tbTitleVersion;
    internal System.Windows.Shapes.Ellipse? dotTitleUpdate;
    internal Border? borderUpdateBanner;
    internal TextBlock? tbUpdateBannerTitle;
    internal TextBlock? tbUpdateBannerDetail;
    internal TextBlock? tbUpdateBannerPercent;
    internal Border? borderUpdateProgressTrack;
    internal Border? borderUpdateProgressFill;
    internal TranslateTransform? updateProgressIndeterminateTrans;
    internal RotateTransform? updateBannerIconRot;
    internal System.Windows.Controls.Button? btnMenuAbout;
    internal TextBlock? tbMenuVersion;
    private long _lastMenuClosedTicks;
    private bool _menuWasOpened;
    private long _lastMenuDismissedByOutsideClickTicks;
    internal System.Windows.Controls.Button? btnMin;
    internal System.Windows.Controls.Button? btnCls;
    internal System.Windows.Controls.ComboBox cbDevices = null!;
    private List<AudioDevice>? _pendingDeviceList;
    private EventHandler? _dropDownOpenHandler;
    internal Border borderHotkey = null!;
    internal TextBlock tbHotkey = null!;
    internal TextBlock? tbHotkeySubtitle;
    internal TextBlock? tbHeroHotkeyPrefix;
    internal TextBlock? tbHeroHotkey;
    internal TextBlock? tbHeroHotkeySuffix;
    internal System.Windows.Controls.Button? btnHotkeyMode;
    internal System.Windows.Controls.Button btnRecordHotkey = null!;
    internal System.Windows.Controls.Button? btnSettingsToggle;
    internal RotateTransform? settingsGearRot;
    internal RotateTransform? settingsChevronRot;
    internal SettingsWindow? _settingsWindow;
    internal SettingsWindow SettingsPopupWindow => _settingsWindow!;
    internal System.Windows.Controls.CheckBox cbEnableOsd = null!;
    internal Grid? panelOsdDuration;
    internal Slider sliderOsdDuration = null!;
    internal Border? borderOsdDurationKeycap;
    internal System.Windows.Controls.TextBox txtOsdDuration = null!;
    internal Grid? panelSoundVolume;
    internal Slider sliderSoundVolume = null!;
    internal Border? borderSoundVolumeKeycap;
    internal System.Windows.Controls.TextBox txtSoundVolume = null!;
    internal System.Windows.Controls.CheckBox cbStartup = null!;
    internal System.Windows.Controls.CheckBox cbStartMinimized = null!;
    internal System.Windows.Controls.CheckBox cbLightMode = null!;
    internal System.Windows.Controls.CheckBox cbRunAsAdmin = null!;
    internal System.Windows.Controls.CheckBox cbSoundFeedback = null!;
    internal TextBlock tbStoragePath = null!;
    internal Border borderWarning = null!;
    internal TextBlock tbWarningMessage = null!;
    internal Border borderWarningIcon = null!;
    internal System.Windows.Shapes.Path pathWarningIcon = null!;
    internal ScrollViewer contentScrollViewer = null!;
    internal Grid? windowScaleHost;
    internal ScaleTransform? rootLayoutScaleTransform;
    internal Border? rootBorder;
    internal System.Windows.Shapes.Rectangle? themeTransitionOverlay;
    internal RotateTransform? themeIconRot;
    internal StackPanel? panelHeroModeChips;
    internal Border? chipMuteLock;
    internal Border? chipSyncAllMics;
    internal System.Windows.Controls.Button? btnOsdPosCenter;
    internal System.Windows.Controls.Button? btnOsdPosBottom;
    internal System.Windows.Controls.Button? btnOsdPosTop;
    internal TranslateTransform? warningTranslate;
    internal Border? borderModalOverlay;
    internal Border? borderModalCard;
    internal TranslateTransform? modalCardMove;
    internal TextBlock? tbModalTitle;
    internal TextBlock? tbModalMessage;
    internal System.Windows.Controls.Button? btnModalCancel;
    internal System.Windows.Controls.Button? btnModalConfirm;

    private bool? _lastDisplayedMuteState;
    private bool _soundVolumeChangedDuringDrag;
    private bool _isPointerInteractingWithVolumeSlider;
    private int _warningSequenceId;
    private bool _isTemporaryStatusActive;
    private Action? _pendingModalConfirmAction;

    private System.Drawing.Icon? _icoSmall;
    private System.Drawing.Icon? _icoBig;
    private IntPtr _hIconSmall = IntPtr.Zero;
    private IntPtr _hIconBig = IntPtr.Zero;
    private HwndSource? _hwndSource;
    private SolidColorBrush? _recordingPulseBrush;
    private bool _isMinimizing;
    private bool _isOpeningFromTray;
    private WindowFade? _fade;
    /// <summary>The content rises this far into place. It stays inside the 14px margin, so nothing is cut off.</summary>
    private static readonly Vector ContentOffset = new(0, 8);
    private DipRect? _cachedWindowWorkArea;

    private static readonly Geometry IconCheck = Freeze(Geometry.Parse("M9 16.17L4.83 12l-1.42 1.41L9 19 21 7l-1.41-1.41z"));
    private static readonly Geometry IconWarning = Freeze(Geometry.Parse("M1 21h22L12 2 1 21zm12-3h-2v-2h2v2zm0-4h-2v-4h2v4z"));
    private static readonly Geometry MoonIconGeometry = Freeze(Geometry.Parse("M21,12.79A9,9 0 1 1 11.21,3 7,7 0 0 0 21,12.79z"));
    private static readonly Geometry SunIconGeometry = Freeze(Geometry.Parse("M12,7 A5,5 0 1 0 12,17 A5,5 0 1 0 12,7 Z M11,1 H13 V4 H11 Z M11,20 H13 V23 H11 Z M1,11 H4 V13 H1 Z M20,11 H23 V13 H20 Z M4.22,3.51 L5.64,4.93 L4.22,6.34 L2.81,4.93 Z M18.36,17.66 L19.78,19.07 L18.36,20.49 L16.95,19.07 Z M4.22,20.49 L5.64,19.07 L4.22,17.66 L2.81,19.07 Z M18.36,6.34 L19.78,4.93 L18.36,3.51 L16.95,4.93 Z"));

    private const int WM_DESTROY = 0x0002;
    private const int WM_SETTINGCHANGE = 0x001A;
    private const int WM_DISPLAYCHANGE = 0x007E;
    private const int WM_DPICHANGED = 0x02E0;
    private const int WM_EXITSIZEMOVE = 0x0232;
    private const int WM_DEVICECHANGE = 0x0219;
    private const int WM_SYSCOMMAND = 0x0112;
    private const int SC_MINIMIZE = 0xF020;
    private const int SC_RESTORE = 0xF120;
    private const int WM_NCLBUTTONDOWN = 0x00A1;
    private const int HTCAPTION = 0x0002;
    private const int WM_SETICON = 0x0080;
    private const int WM_GETICON = 0x007F;
    private const int ICON_SMALL = 0;
    private const int ICON_BIG = 1;
    private const int ICON_SMALL2 = 2;
    private const int GCLP_HICON = -14;
    private const int GCLP_HICONSM = -34;

    [DllImport("user32.dll", EntryPoint = "SetClassLongPtr", CharSet = CharSet.Auto)]
    private static extern IntPtr SetClassLongPtr64(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    [DllImport("user32.dll", EntryPoint = "SetClassLong", CharSet = CharSet.Auto)]
    private static extern int SetClassLong32(IntPtr hWnd, int nIndex, int dwNewLong);

    private static IntPtr SetClassLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong)
    {
        if (IntPtr.Size == 8)
            return SetClassLongPtr64(hWnd, nIndex, dwNewLong);
        else
            return new IntPtr(SetClassLong32(hWnd, nIndex, dwNewLong.ToInt32()));
    }

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Auto)]
    private static extern int RegisterWindowMessage(string lpString);

    public static readonly int WM_SHOWME = RegisterWindowMessage("MICMUTE_SHOW_WINDOW_MSG_7FA5D9E0");
    public static readonly int WM_TASKBARCREATED = RegisterWindowMessage("TaskbarCreated");

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool ReleaseCapture();

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool ChangeWindowMessageFilterEx(IntPtr hWnd, uint msg, uint action, IntPtr pChangeFilterStruct);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool ChangeWindowMessageFilter(uint msg, uint action);

    private const uint MONITOR_DEFAULTTONEAREST = 0x00000002;
    private const int MDT_EFFECTIVE_DPI = 0;

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(POINT pt, uint dwFlags);

    [DllImport("shcore.dll")]
    private static extern int GetDpiForMonitor(IntPtr hmonitor, int dpiType, out uint dpiX, out uint dpiY);

    private static T Freeze<T>(T freezable) where T : Freezable
    {
        if (freezable.CanFreeze)
        {
            freezable.Freeze();
        }
        return freezable;
    }

    public MainWindow(AudioController audioController)
    {
        InitializeComponent();
        this.StateChanged += MainWindow_StateChanged;
        this.Activated += (s, e) => { _hotkeyManager?.RefreshHook(); };
        this.PreviewMouseDown += MainWindow_PreviewMouseDown;
        this.PreviewKeyDown += MainWindow_ModalPreviewKeyDown;
        this.Deactivated += MainWindow_Deactivated;
        this.LocationChanged += MainWindow_LocationChanged;
        _preferredWidth = Width > 0 ? Width : 412.0;
        _deviceRefreshDebouncer = new DispatcherDebouncer(Dispatcher);
        _statusDebouncer = new DispatcherDebouncer(Dispatcher);
        _volumeAudioDebouncer = new DispatcherDebouncer(Dispatcher);
        _audioController = audioController;
        _deviceRefreshCoordinator = new LatestRefreshCoordinator<List<AudioDevice>>(
            _audioController.GetDeviceChoicesAsync,
            ApplyDeviceList,
            retryDelay: TimeSpan.FromMilliseconds(500),
            onFailure: ex => AudioController_WarningNotification(this, "Failed to refresh microphones: " + ex.Message),
            dispatcher: Dispatcher);
        _audioController.MuteStateChanged += AudioController_MuteStateChanged;
        _audioController.DevicesChanged += AudioController_DevicesChanged;
        _audioController.WarningNotification += AudioController_WarningNotification;
        SettingsManager.SaveFailed += SettingsManager_SaveFailed;
        new WindowInteropHelper(this).EnsureHandle();
        RefreshDeviceList();
        LoadSettingsIntoUI();
        UpdateMuteStateUI(_audioController.IsMuted);
        _isInitialized = true;

        if (System.Windows.Application.Current != null)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
            {
                if (!_isDisposed)
                {
                    _settingsWindow?.WarmUpHandle();
                }
            }));
            if (!string.IsNullOrWhiteSpace(App.UpdatedFromVersion))
            {
                string currentVer = UpdateManager.GetCurrentVersionDisplay();
                ApplyUpdateVisualState(UpdatePhase.UpToDate, $"Up to date (v{currentVer})", "Latest version installed", 100, "Up to date", badgeActive: false, showBanner: false);
                ShowTemporaryStatus($"Updated to MicMute v{currentVer}!");
            }
            else if (App.UpdateFailed)
            {
                ShowTemporaryStatus("The update could not be installed. MicMute is unchanged.");
            }
            if (SettingsManager.TakeLoadWarning() is string loadWarning) ShowTemporaryStatus(loadWarning);
            ScheduleAutomaticUpdateChecks();
        }
    }

    public void InitializeComponent()
    {
        if (_contentLoaded) return;
        _contentLoaded = true;

        Window root = LoadWindowRoot();
        if (root != null)
        {
            this.Resources = root.Resources;
            this.Title = root.Title;
            this.Width = root.Width;
            if (!double.IsNaN(root.Height)) this.Height = root.Height;
            this.SizeToContent = root.SizeToContent;
            this.WindowStyle = root.WindowStyle;
            this.AllowsTransparency = root.AllowsTransparency;
            this.Background = root.Background;
            this.ResizeMode = root.ResizeMode;
            this.WindowStartupLocation = root.WindowStartupLocation;
            this.SnapsToDevicePixels = root.SnapsToDevicePixels;
            this.UseLayoutRounding = root.UseLayoutRounding;
            TextOptions.SetTextFormattingMode(this, TextOptions.GetTextFormattingMode(root));
            TextOptions.SetTextRenderingMode(this, TextOptions.GetTextRenderingMode(root));
            TextOptions.SetTextHintingMode(this, TextOptions.GetTextHintingMode(root));
            RenderOptions.SetEdgeMode(this, RenderOptions.GetEdgeMode(root));
            RenderOptions.SetBitmapScalingMode(this, RenderOptions.GetBitmapScalingMode(root));

            // Bind all controls from root before detaching content
            btnStateToggle = (System.Windows.Controls.Button)root.FindName("btnStateToggle");
            tbStatusText = (TextBlock)root.FindName("tbStatusText");
            dotStatus = root.FindName("dotStatus") as System.Windows.Shapes.Ellipse;
            dotGlowHalo = root.FindName("dotGlowHalo") as System.Windows.Shapes.Ellipse;
            borderStatusCapsule = root.FindName("borderStatusCapsule") as Border;
            btnTitleTheme = root.FindName("btnTitleTheme") as System.Windows.Controls.Button;
            pathTitleTheme = root.FindName("pathTitleTheme") as System.Windows.Shapes.Path;
            titleBarIcon = root.FindName("titleBarIcon") as System.Windows.Shapes.Path;
            btnAppMenu = root.FindName("btnAppMenu") as System.Windows.Controls.Button;
            appMenuChevronRot = root.FindName("appMenuChevronRot") as RotateTransform;
            popupAppMenu = root.FindName("popupAppMenu") as System.Windows.Controls.Primitives.Popup;
            borderAppMenu = root.FindName("borderAppMenu") as Border;
            appMenuTranslate = root.FindName("appMenuTranslate") as TranslateTransform;
            btnMenuStartupState = root.FindName("btnMenuStartupState") as System.Windows.Controls.Button;
            borderMenuStartupBadge = root.FindName("borderMenuStartupBadge") as Border;
            tbMenuStartupBadge = root.FindName("tbMenuStartupBadge") as TextBlock;
            btnMenuSyncAllMics = root.FindName("btnMenuSyncAllMics") as System.Windows.Controls.Button;
            borderMenuSyncBadge = root.FindName("borderMenuSyncBadge") as Border;
            tbMenuSyncBadge = root.FindName("tbMenuSyncBadge") as TextBlock;
            btnMenuLockMute = root.FindName("btnMenuLockMute") as System.Windows.Controls.Button;
            borderMenuLockBadge = root.FindName("borderMenuLockBadge") as Border;
            tbMenuLockBadge = root.FindName("tbMenuLockBadge") as TextBlock;
            btnMenuCheckUpdates = root.FindName("btnMenuCheckUpdates") as System.Windows.Controls.Button;
            tbMenuCheckUpdates = root.FindName("tbMenuCheckUpdates") as TextBlock;
            borderMenuUpdateBadge = root.FindName("borderMenuUpdateBadge") as Border;
            tbMenuUpdateBadge = root.FindName("tbMenuUpdateBadge") as TextBlock;
            menuUpdateIconRot = root.FindName("menuUpdateIconRot") as RotateTransform;
            tbTitleVersion = root.FindName("tbTitleVersion") as TextBlock;
            dotTitleUpdate = root.FindName("dotTitleUpdate") as System.Windows.Shapes.Ellipse;
            borderUpdateBanner = root.FindName("borderUpdateBanner") as Border;
            tbUpdateBannerTitle = root.FindName("tbUpdateBannerTitle") as TextBlock;
            tbUpdateBannerDetail = root.FindName("tbUpdateBannerDetail") as TextBlock;
            tbUpdateBannerPercent = root.FindName("tbUpdateBannerPercent") as TextBlock;
            borderUpdateProgressTrack = root.FindName("borderUpdateProgressTrack") as Border;
            borderUpdateProgressFill = root.FindName("borderUpdateProgressFill") as Border;
            updateProgressIndeterminateTrans = root.FindName("updateProgressIndeterminateTrans") as TranslateTransform;
            updateBannerIconRot = root.FindName("updateBannerIconRot") as RotateTransform;
            btnMenuAbout = root.FindName("btnMenuAbout") as System.Windows.Controls.Button;
            tbMenuVersion = root.FindName("tbMenuVersion") as TextBlock;

            if (popupAppMenu != null)
            {
                popupAppMenu.Resources = this.Resources;
                popupAppMenu.Opened += (s, e) =>
                {
                    _menuWasOpened = true;
                    AnimateAppMenuOpenState(isOpen: true);
                };
                popupAppMenu.Closed += (s, e) =>
                {
                    if (_menuWasOpened)
                    {
                        _menuWasOpened = false;
                        _lastMenuClosedTicks = Environment.TickCount64;
                    }
                    AnimateAppMenuOpenState(isOpen: false);
                };
            }

            if (btnAppMenu != null)
            {
                btnAppMenu.Click += BtnAppMenu_Click;
            }

            if (btnMenuStartupState != null)
            {
                btnMenuStartupState.Click += BtnMenuStartupState_Click;
            }

            if (btnMenuSyncAllMics != null)
            {
                btnMenuSyncAllMics.Click += BtnMenuSyncAllMics_Click;
            }

            if (btnMenuLockMute != null)
            {
                btnMenuLockMute.Click += BtnMenuLockMute_Click;
            }

            if (btnMenuCheckUpdates != null)
            {
                btnMenuCheckUpdates.Click += BtnMenuCheckUpdates_Click;
            }

            if (btnMenuAbout != null)
            {
                btnMenuAbout.Click += BtnMenuAbout_Click;
            }

            string currentVersionDisplay = UpdateManager.GetCurrentVersionDisplay();
            if (tbTitleVersion != null)
            {
                tbTitleVersion.Text = $"v{currentVersionDisplay}";
            }
            if (tbMenuVersion != null)
            {
                tbMenuVersion.Text = $"Version {currentVersionDisplay}";
            }
            if (btnAppMenu != null)
            {
                btnAppMenu.ToolTip = $"MicMute v{currentVersionDisplay} Menu";
            }

            cbDevices = (System.Windows.Controls.ComboBox)root.FindName("cbDevices");
            borderHotkey = (Border)root.FindName("borderHotkey");
            tbHotkey = (TextBlock)root.FindName("tbHotkey");
            tbHotkeySubtitle = root.FindName("tbHotkeySubtitle") as TextBlock;
            tbHeroHotkeyPrefix = root.FindName("tbHeroHotkeyPrefix") as TextBlock;
            tbHeroHotkey = root.FindName("tbHeroHotkey") as TextBlock;
            tbHeroHotkeySuffix = root.FindName("tbHeroHotkeySuffix") as TextBlock;
            btnHotkeyMode = root.FindName("btnHotkeyMode") as System.Windows.Controls.Button;
            btnRecordHotkey = (System.Windows.Controls.Button)root.FindName("btnRecordHotkey");
            btnSettingsToggle = root.FindName("btnSettingsToggle") as System.Windows.Controls.Button;
            settingsGearRot = root.FindName("settingsGearRot") as RotateTransform;
            settingsChevronRot = root.FindName("settingsChevronRot") as RotateTransform;
            cbLightMode = (System.Windows.Controls.CheckBox)root.FindName("cbLightMode");

            // Host secondary settings inside the owned Liquid Glass Settings popup window
            // while keeping all control bindings and handlers single-sourced on MainWindow.
            _settingsWindow = new SettingsWindow(this);
            _settingsWindow.OpenStateChanged += SettingsWindow_OpenStateChanged;

            cbEnableOsd = _settingsWindow.cbEnableOsd;
            panelOsdDuration = _settingsWindow.panelOsdDuration;
            sliderOsdDuration = _settingsWindow.sliderOsdDuration;
            if (sliderOsdDuration != null)
            {
                sliderOsdDuration.Minimum = UiBehavior.MinimumOsdDuration;
                sliderOsdDuration.Maximum = UiBehavior.MaximumOsdDuration;
            }
            borderOsdDurationKeycap = _settingsWindow.borderOsdDurationKeycap;
            txtOsdDuration = _settingsWindow.txtOsdDuration;
            cbStartup = _settingsWindow.cbStartup;
            cbStartMinimized = _settingsWindow.cbStartMinimized;
            cbRunAsAdmin = _settingsWindow.cbRunAsAdmin;
            cbSoundFeedback = _settingsWindow.cbSoundFeedback;
            panelSoundVolume = _settingsWindow.panelSoundVolume;
            sliderSoundVolume = _settingsWindow.sliderSoundVolume;
            if (sliderSoundVolume != null)
            {
                sliderSoundVolume.Minimum = UiBehavior.MinimumSoundVolume;
                sliderSoundVolume.Maximum = UiBehavior.MaximumSoundVolume;
            }
            borderSoundVolumeKeycap = _settingsWindow.borderSoundVolumeKeycap;
            txtSoundVolume = _settingsWindow.txtSoundVolume;
            tbStoragePath = _settingsWindow.tbStoragePath;
            borderWarning = (Border)root.FindName("borderWarning");
            tbWarningMessage = (TextBlock)root.FindName("tbWarningMessage");
            borderWarningIcon = (Border)root.FindName("borderWarningIcon");
            pathWarningIcon = (System.Windows.Shapes.Path)root.FindName("pathWarningIcon");
            contentScrollViewer = (ScrollViewer)root.FindName("contentScrollViewer");
            windowScaleHost = root.FindName("windowScaleHost") as Grid;
            rootLayoutScaleTransform = this.Resources["WindowContentScaleTransform"] as ScaleTransform;
            if (rootLayoutScaleTransform == null && windowScaleHost != null)
            {
                rootLayoutScaleTransform = new ScaleTransform(1.0, 1.0);
                windowScaleHost.LayoutTransform = rootLayoutScaleTransform;
            }
            rootBorder = root.FindName("rootBorder") as Border;
            themeTransitionOverlay = root.FindName("themeTransitionOverlay") as System.Windows.Shapes.Rectangle;
            themeIconRot = root.FindName("themeIconRot") as RotateTransform;
            panelHeroModeChips = root.FindName("panelHeroModeChips") as StackPanel;
            chipMuteLock = root.FindName("chipMuteLock") as Border;
            chipSyncAllMics = root.FindName("chipSyncAllMics") as Border;
            btnOsdPosCenter = _settingsWindow.btnOsdPosCenter;
            btnOsdPosBottom = _settingsWindow.btnOsdPosBottom;
            btnOsdPosTop = _settingsWindow.btnOsdPosTop;
            if (btnOsdPosCenter != null) btnOsdPosCenter.Click += BtnOsdPosCenter_Click;
            if (btnOsdPosBottom != null) btnOsdPosBottom.Click += BtnOsdPosBottom_Click;
            if (btnOsdPosTop != null) btnOsdPosTop.Click += BtnOsdPosTop_Click;
            warningTranslate = root.FindName("warningTranslate") as TranslateTransform;
            borderModalOverlay = root.FindName("borderModalOverlay") as Border;
            borderModalCard = root.FindName("borderModalCard") as Border;
            modalCardMove = root.FindName("modalCardMove") as TranslateTransform;
            tbModalTitle = root.FindName("tbModalTitle") as TextBlock;
            tbModalMessage = root.FindName("tbModalMessage") as TextBlock;
            btnModalCancel = root.FindName("btnModalCancel") as System.Windows.Controls.Button;
            btnModalConfirm = root.FindName("btnModalConfirm") as System.Windows.Controls.Button;
            if (btnModalCancel != null) btnModalCancel.Click += BtnModalCancel_Click;
            if (btnModalConfirm != null) btnModalConfirm.Click += BtnModalConfirm_Click;
            if (borderModalOverlay != null)
            {
                borderModalOverlay.MouseLeftButtonDown += (s, e) =>
                {
                    if (ReferenceEquals(e.OriginalSource, borderModalOverlay))
                    {
                        CloseConfirmationModal();
                        e.Handled = true;
                    }
                };
            }

            // Event hooks
            var titleBar = (Border)root.FindName("borderTitleBar");
            if (titleBar != null) titleBar.MouseLeftButtonDown += TitleBar_MouseLeftButtonDown;
            btnMin = (System.Windows.Controls.Button)root.FindName("btnMinimize");
            if (btnMin != null) btnMin.Click += MinimizeButton_Click;
            btnCls = (System.Windows.Controls.Button)root.FindName("btnClose");
            if (btnCls != null) btnCls.Click += CloseButton_Click;
            if (btnTitleTheme != null) btnTitleTheme.Click += BtnTitleTheme_Click;
            if (btnSettingsToggle != null)
            {
                btnSettingsToggle.Click += BtnSettingsToggle_Click;
                btnSettingsToggle.MouseEnter += (_, _) => AnimateSettingsGear(isHovered: true, isOpen: _settingsWindow?.IsSettingsOpen == true);
                btnSettingsToggle.MouseLeave += (_, _) => AnimateSettingsGear(isHovered: false, isOpen: _settingsWindow?.IsSettingsOpen == true);
            }
            if (_settingsWindow.btnOpenFolder != null) _settingsWindow.btnOpenFolder.Click += BtnOpenDataFolder_Click;
            if (_settingsWindow.btnChangeFolder != null) _settingsWindow.btnChangeFolder.Click += BtnChangeDataFolder_Click;
            if (_settingsWindow.btnResetData != null) _settingsWindow.btnResetData.Click += BtnResetSettings_Click;

            try
            {
                using Stream? iconStream = typeof(MainWindow).Assembly.GetManifestResourceStream("MicMute.app.ico");
                if (iconStream != null)
                {
                    var decoder = BitmapDecoder.Create(iconStream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                    var bestFrame = decoder.Frames.OrderByDescending(f => f.PixelWidth * f.PixelHeight).FirstOrDefault() ?? decoder.Frames[0];
                    this.Icon = bestFrame;
                }
            }
            catch (Exception ex)
            {
                DiagnosticLogger.LogError("Failed to load embedded window icon", ex);
            }

            this.ShowInTaskbar = true;
            if (root.FontFamily != null)
            {
                this.FontFamily = root.FontFamily;
            }
            this.FontWeight = root.FontWeight;

            // Now safely detach content, attach to this Window, and close temporary XAML root
            var content = root.Content;
            root.Content = null;
            root.Resources = new ResourceDictionary();
            this.Content = content;
            if (rootBorder != null) _fade = new WindowFade(this, rootBorder, contentScrollViewer);
            try { root.Close(); } catch { }
        }

        if (btnStateToggle != null) btnStateToggle.Click += BtnStateToggle_Click;
        if (cbDevices != null)
        {
            cbDevices.SelectionChanged += CbDevices_SelectionChanged;
            cbDevices.DropDownOpened += CbDevices_DropDownOpened;
            cbDevices.DropDownClosed += CbDevices_DropDownClosed;
            _dropDownOpenHandler = (s, e) =>
            {
                if (!cbDevices.IsDropDownOpen)
                {
                    CbDevices_DropDownClosed(s, e);
                }
            };
            System.ComponentModel.DependencyPropertyDescriptor.FromProperty(System.Windows.Controls.ComboBox.IsDropDownOpenProperty, typeof(System.Windows.Controls.ComboBox))
                ?.AddValueChanged(cbDevices, _dropDownOpenHandler);
        }
        if (btnHotkeyMode != null) btnHotkeyMode.Click += BtnHotkeyMode_Click;
        if (btnRecordHotkey != null) btnRecordHotkey.Click += BtnRecordHotkey_Click;
        if (cbEnableOsd != null)
        {
            cbEnableOsd.Checked += CbEnableOsd_Checked;
            cbEnableOsd.Unchecked += CbEnableOsd_Unchecked;
        }
        if (sliderOsdDuration != null) sliderOsdDuration.ValueChanged += SliderOsdDuration_ValueChanged;
        if (borderOsdDurationKeycap != null)
        {
            borderOsdDurationKeycap.MouseLeftButtonDown += (s, e) =>
            {
                txtOsdDuration?.Focus();
                if (e.ClickCount >= 2)
                {
                    txtOsdDuration?.SelectAll();
                }
                else if (txtOsdDuration != null)
                {
                    txtOsdDuration.CaretIndex = txtOsdDuration.Text.Length;
                }
                e.Handled = true;
            };
        }
        if (txtOsdDuration != null)
        {
            txtOsdDuration.PreviewMouseLeftButtonDown += (s, e) =>
            {
                if (e.ClickCount >= 2)
                {
                    txtOsdDuration.SelectAll();
                    e.Handled = true;
                }
            };
            txtOsdDuration.GotFocus += (s, e) =>
            {
                _osdDurationBeforeEdit = SettingsManager.Load().OsdDuration;
            };
            txtOsdDuration.LostFocus += TxtOsdDuration_LostFocus;
            txtOsdDuration.KeyDown += TxtOsdDuration_KeyDown;
            txtOsdDuration.TextChanged += TxtOsdDuration_TextChanged;
        }
        if (cbStartup != null)
        {
            cbStartup.Checked += CbStartup_Checked;
            cbStartup.Unchecked += CbStartup_Unchecked;
        }
        if (cbStartMinimized != null)
        {
            cbStartMinimized.Checked += CbStartMinimized_Checked;
            cbStartMinimized.Unchecked += CbStartMinimized_Unchecked;
        }
        if (cbLightMode != null)
        {
            cbLightMode.Checked += CbLightMode_Checked;
            cbLightMode.Unchecked += CbLightMode_Unchecked;
        }
        if (cbRunAsAdmin != null)
        {
            cbRunAsAdmin.Checked += CbRunAsAdmin_Checked;
            cbRunAsAdmin.Unchecked += CbRunAsAdmin_Unchecked;
        }
        if (cbSoundFeedback != null)
        {
            cbSoundFeedback.Checked += CbSoundFeedback_Checked;
            cbSoundFeedback.Unchecked += CbSoundFeedback_Unchecked;
        }
        if (sliderSoundVolume != null)
        {
            sliderSoundVolume.ValueChanged += SliderSoundVolume_ValueChanged;
            sliderSoundVolume.AddHandler(UIElement.PreviewMouseLeftButtonDownEvent,
                new MouseButtonEventHandler((_, _) => _isPointerInteractingWithVolumeSlider = true),
                handledEventsToo: true);
            sliderSoundVolume.AddHandler(UIElement.PreviewMouseLeftButtonUpEvent,
                new MouseButtonEventHandler(SliderSoundVolume_PreviewMouseLeftButtonUp),
                handledEventsToo: true);
            sliderSoundVolume.LostMouseCapture += (_, _) =>
            {
                if (Mouse.LeftButton != MouseButtonState.Pressed)
                {
                    _isPointerInteractingWithVolumeSlider = false;
                    _soundVolumeChangedDuringDrag = false;
                }
            };
        }
        if (borderSoundVolumeKeycap != null)
        {
            borderSoundVolumeKeycap.MouseLeftButtonDown += (s, e) =>
            {
                txtSoundVolume?.Focus();
                if (e.ClickCount >= 2)
                {
                    txtSoundVolume?.SelectAll();
                }
                else if (txtSoundVolume != null)
                {
                    txtSoundVolume.CaretIndex = txtSoundVolume.Text.Length;
                }
                e.Handled = true;
            };
        }
        if (txtSoundVolume != null)
        {
            txtSoundVolume.PreviewMouseLeftButtonDown += (s, e) =>
            {
                if (e.ClickCount >= 2)
                {
                    txtSoundVolume.SelectAll();
                    e.Handled = true;
                }
            };
            txtSoundVolume.GotFocus += (s, e) =>
            {
                _soundVolumeBeforeEdit = SettingsManager.Load().SoundVolume;
            };
            txtSoundVolume.LostFocus += TxtSoundVolume_LostFocus;
            txtSoundVolume.KeyDown += TxtSoundVolume_KeyDown;
            txtSoundVolume.TextChanged += TxtSoundVolume_TextChanged;
        }
        if (cbDevices != null && contentScrollViewer != null)
        {
            cbDevices.PreviewMouseWheel += (s, e) =>
            {
                if (!cbDevices.IsDropDownOpen)
                {
                    e.Handled = true;
                    var eventArg = new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta)
                    {
                        RoutedEvent = UIElement.MouseWheelEvent,
                        Source = s
                    };
                    contentScrollViewer.RaiseEvent(eventArg);
                }
            };
        }
        this.SizeChanged += MainWindow_SizeChanged;
        this.PreviewMouseLeftButtonDown += (s, e) =>
        {
            if (!this.IsActive)
            {
                this.Activate();
            }
        };
        this.IsVisibleChanged += (_, _) =>
        {
            if (!this.IsVisible)
            {
                CloseSettingsWindow(immediate: true);
                CloseAppMenuAnimated(immediate: true);
                ClearThemeOverlay();
                StopRepeatingAnimations();
            }
        };
    }

    // XAML can start programs, so only the copy built into the exe is ever loaded, never a file next to it.
    private static Window LoadWindowRoot()
    {
        using Stream stream = typeof(MainWindow).Assembly.GetManifestResourceStream("MicMute.MainWindow.xaml")
            ?? throw new FileNotFoundException("Embedded MainWindow.xaml was not found.");
        using StreamReader reader = new(stream);
        string xaml = Regex.Replace(reader.ReadToEnd(), @"\s+x:Class=""[^""]+""", "");
        xaml = Regex.Replace(xaml, @"\s+(Click|MouseLeftButtonDown|SelectionChanged|Checked|Unchecked|ValueChanged|LostFocus|KeyDown|TextChanged)=""[^""]+""", "");
        Window root = (Window)XamlReader.Parse(xaml);
        bool valid = root.FindName("btnStateToggle") is System.Windows.Controls.Button
            && root.FindName("tbStatusText") is TextBlock
            && root.FindName("cbDevices") is System.Windows.Controls.ComboBox
            && root.FindName("tbHotkey") is TextBlock
            && root.FindName("btnRecordHotkey") is System.Windows.Controls.Button
            && root.FindName("btnSettingsToggle") is System.Windows.Controls.Button
            && root.FindName("cbLightMode") is System.Windows.Controls.CheckBox
            && root.FindName("borderWarning") is Border
            && root.FindName("tbWarningMessage") is TextBlock
            && root.FindName("contentScrollViewer") is ScrollViewer;
        if (valid) return root;
        root.Close();
        throw new InvalidDataException("MainWindow.xaml is missing required controls.");
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        WindowInteropHelper windowInteropHelper = new WindowInteropHelper(this);
        IntPtr hwnd = windowInteropHelper.Handle;
        try
        {
            ChangeWindowMessageFilter((uint)WM_SHOWME, 1);
            ChangeWindowMessageFilterEx(hwnd, (uint)WM_SHOWME, 1, IntPtr.Zero);
            ChangeWindowMessageFilter((uint)WM_TASKBARCREATED, 1);
            ChangeWindowMessageFilterEx(hwnd, (uint)WM_TASKBARCREATED, 1, IntPtr.Zero);
        }
        catch (Exception ex)
        {
            DiagnosticLogger.LogError("ChangeWindowMessageFilter failed", ex);
        }

        try
        {
            using Stream? iconStream = typeof(MainWindow).Assembly.GetManifestResourceStream("MicMute.app.ico");
            if (iconStream != null)
            {
                using var ms = new MemoryStream();
                iconStream.CopyTo(ms);
                byte[] iconBytes = ms.ToArray();
                using (var ms1 = new MemoryStream(iconBytes))
                {
                    _icoSmall = new System.Drawing.Icon(ms1, 16, 16);
                    _hIconSmall = _icoSmall.Handle;
                }
                using (var ms2 = new MemoryStream(iconBytes))
                {
                    _icoBig = new System.Drawing.Icon(ms2, 32, 32);
                    _hIconBig = _icoBig.Handle;
                }
                if (_hIconSmall != IntPtr.Zero)
                {
                    SendMessage(hwnd, WM_SETICON, (IntPtr)ICON_SMALL, _hIconSmall);
                    try { SetClassLongPtr(hwnd, GCLP_HICONSM, _hIconSmall); } catch (Exception ex) { DiagnosticLogger.LogWarning("Failed to set small icon: " + ex.Message); }
                }
                if (_hIconBig != IntPtr.Zero)
                {
                    SendMessage(hwnd, WM_SETICON, (IntPtr)ICON_BIG, _hIconBig);
                    try { SetClassLongPtr(hwnd, GCLP_HICON, _hIconBig); } catch (Exception ex) { DiagnosticLogger.LogWarning("Failed to set big icon: " + ex.Message); }
                }
            }
        }
        catch (Exception ex) { DiagnosticLogger.LogError("Error setting window icons", ex); }

        _hwndSource = HwndSource.FromHwnd(hwnd);
        _hwndSource?.AddHook(HwndMessageHook);
        _hotkeyManager = new HotkeyManager(hwnd);
        _hotkeyManager.HotkeyPressed += HotkeyManager_HotkeyPressed;
        _hotkeyManager.HotkeyReleased += HotkeyManager_HotkeyReleased;
        AppSettings appSettings = SettingsManager.Load();
        RegisterGlobalHotkey(appSettings.Hotkey, appSettings.HotkeyModifiers);
        ApplyAdaptiveScreenConstraints(isInitialPlacement: true);
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        _cachedWindowWorkArea = null;
        if (_isInitialized && !_isDisposed)
        {
            ApplyAdaptiveScreenConstraints(isInitialPlacement: false);
        }
    }

    private (double ScaleX, double ScaleY) GetMonitorDpiScale(Screen screen, IntPtr hwnd, bool useWindowMonitor)
    {
        try
        {
            IntPtr hMonitor = IntPtr.Zero;
            if (useWindowMonitor && hwnd != IntPtr.Zero)
            {
                hMonitor = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
            }
            if (hMonitor == IntPtr.Zero)
            {
                var center = new POINT
                {
                    X = screen.Bounds.Left + screen.Bounds.Width / 2,
                    Y = screen.Bounds.Top + screen.Bounds.Height / 2
                };
                hMonitor = MonitorFromPoint(center, MONITOR_DEFAULTTONEAREST);
            }
            if (hMonitor != IntPtr.Zero
                && GetDpiForMonitor(hMonitor, MDT_EFFECTIVE_DPI, out uint dpiX, out uint dpiY) == 0
                && dpiX > 0 && dpiY > 0)
            {
                return (dpiX / 96.0, dpiY / 96.0);
            }
        }
        catch
        {
        }

        DpiScale dpi = VisualTreeHelper.GetDpi(this);
        return (dpi.DpiScaleX > 0 ? dpi.DpiScaleX : 1.0, dpi.DpiScaleY > 0 ? dpi.DpiScaleY : 1.0);
    }

    private DipRect? GetTargetWorkAreaDip(bool preferCursorScreen)
    {
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        Screen? screen = null;
        bool useWindowMonitor = false;
        if (hwnd != IntPtr.Zero && !preferCursorScreen)
        {
            screen = Screen.FromHandle(hwnd);
            useWindowMonitor = screen != null;
        }
        if (screen == null)
        {
            screen = Screen.FromPoint(System.Windows.Forms.Cursor.Position) ?? Screen.PrimaryScreen;
        }
        if (screen == null) return null;

        var (scaleX, scaleY) = GetMonitorDpiScale(screen, hwnd, useWindowMonitor);
        return new DipRect(
            screen.WorkingArea.Left / scaleX,
            screen.WorkingArea.Top / scaleY,
            screen.WorkingArea.Width / scaleX,
            screen.WorkingArea.Height / scaleY);
    }

    internal DipRect? GetWorkAreaForWindow(Window target)
    {
        IntPtr hwnd = new WindowInteropHelper(target).Handle;
        Screen? screen = hwnd != IntPtr.Zero ? Screen.FromHandle(hwnd) : null;
        bool useWindowMonitor = screen != null;
        if (screen == null)
        {
            return GetTargetWorkAreaDip(preferCursorScreen: false);
        }
        var (scaleX, scaleY) = GetMonitorDpiScale(screen, hwnd, useWindowMonitor);
        return new DipRect(
            screen.WorkingArea.Left / scaleX,
            screen.WorkingArea.Top / scaleY,
            screen.WorkingArea.Width / scaleX,
            screen.WorkingArea.Height / scaleY);
    }

    public void ApplyAdaptiveScreenConstraints(bool isInitialPlacement)
    {
        try
        {
            DipRect? workArea = GetTargetWorkAreaDip(preferCursorScreen: isInitialPlacement);
            if (!workArea.HasValue) return;
            ApplyAdaptiveBounds(workArea.Value, isInitialPlacement);
        }
        catch
        {
            double workHeight = SystemParameters.WorkArea.Height;
            this.MaxHeight = UiBehavior.CalculateAdaptiveMaxHeight(workHeight);
        }
    }

    private void MainWindow_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        try
        {
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == IntPtr.Zero) return;
            DipRect? workAreaOpt = _hasInitialCentered
                ? (_cachedWindowWorkArea ??= GetTargetWorkAreaDip(preferCursorScreen: false))
                : GetTargetWorkAreaDip(preferCursorScreen: false);
            if (!workAreaOpt.HasValue) return;
            DipRect workArea = workAreaOpt.Value;
            _cachedWindowWorkArea = workArea;

            if (!_hasInitialCentered && this.ActualHeight > 0)
            {
                _hasInitialCentered = true;
                double fallbackWidth = Math.Ceiling(_preferredWidth * _currentUiScale);
                var centered = UiBehavior.CalculateCenteredWindowBounds(
                    workArea,
                    this.ActualWidth > 0 ? this.ActualWidth : fallbackWidth,
                    this.ActualHeight,
                    UiBehavior.DefaultAdaptiveVerticalMargin);
                _isProgrammaticBoundsUpdate = true;
                try
                {
                    this.Left = centered.Left;
                    this.Top = centered.Top;
                }
                finally
                {
                    _isProgrammaticBoundsUpdate = false;
                }
                return;
            }

            double halfMargin = UiBehavior.DefaultAdaptiveVerticalMargin / 2.0;
            double maxTop = workArea.Top + workArea.Height - this.ActualHeight - halfMargin;
            if (this.Top > maxTop)
            {
                _isProgrammaticBoundsUpdate = true;
                try
                {
                    this.Top = Math.Max(workArea.Top + halfMargin, maxTop);
                }
                finally
                {
                    _isProgrammaticBoundsUpdate = false;
                }
            }
        }
        catch (Exception ex)
        {
            DiagnosticLogger.LogError("ClampWindowBoundsToWorkArea failed", ex);
        }
    }

    private void DetachWindowHooksAndIcons(IntPtr hwnd)
    {
        if (_hwndSource != null)
        {
            _hwndSource.RemoveHook(HwndMessageHook);
            _hwndSource = null;
        }
        else if (hwnd != IntPtr.Zero)
        {
            HwndSource.FromHwnd(hwnd)?.RemoveHook(HwndMessageHook);
        }

        if (hwnd != IntPtr.Zero)
        {
            if (_hIconSmall != IntPtr.Zero)
            {
                SendMessage(hwnd, WM_SETICON, (IntPtr)ICON_SMALL, IntPtr.Zero);
                try { SetClassLongPtr(hwnd, GCLP_HICONSM, IntPtr.Zero); } catch { }
            }
            if (_hIconBig != IntPtr.Zero)
            {
                SendMessage(hwnd, WM_SETICON, (IntPtr)ICON_BIG, IntPtr.Zero);
                try { SetClassLongPtr(hwnd, GCLP_HICON, IntPtr.Zero); } catch { }
            }
        }
    }

    private IntPtr HwndMessageHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_DESTROY)
        {
            DetachWindowHooksAndIcons(hwnd);
            return IntPtr.Zero;
        }
        if (msg == WM_GETICON)
        {
            int iconType = wParam.ToInt32();
            if (iconType == ICON_BIG && _hIconBig != IntPtr.Zero)
            {
                handled = true;
                return _hIconBig;
            }
            if ((iconType == ICON_SMALL || iconType == ICON_SMALL2) && _hIconSmall != IntPtr.Zero)
            {
                handled = true;
                return _hIconSmall;
            }
            if (_hIconBig != IntPtr.Zero)
            {
                handled = true;
                return _hIconBig;
            }
        }
        else if (msg == WM_DEVICECHANGE || msg == 0x0218)
        {
            if (msg == 0x0218)
            {
                _hotkeyManager?.RefreshHook();
            }
            TriggerDevicesChanged();
        }
        else if (msg == WM_SYSCOMMAND)
        {
            int command = wParam.ToInt32() & 0xFFF0;
            if (command == SC_MINIMIZE)
            {
                if (!_isMinimizing && WindowState != WindowState.Minimized)
                {
                    handled = true;
                    MinimizeWithAnimation();
                    return IntPtr.Zero;
                }
            }
            else if (command == SC_RESTORE)
            {
                if (WindowState == WindowState.Minimized)
                {
                    handled = true;
                    this.WindowState = WindowState.Normal; // MainWindow_StateChanged fades it in
                    return IntPtr.Zero;
                }
            }
        }
        else if (msg == WM_SHOWME)
        {
            bool wasHiddenOrMin = !this.IsVisible || this.WindowState == WindowState.Minimized;
            if (wasHiddenOrMin)
            {
                PlayOpenFromTrayAnimation();
            }
            else
            {
                CancelMinimize();
                CenterOnScreen();
                this.Activate();
                this.Focus();
                SetForegroundWindow(hwnd);
            }
            handled = true;
        }
        else if (msg == WM_TASKBARCREATED && WM_TASKBARCREATED != 0)
        {
            TaskbarCreated?.Invoke(this, EventArgs.Empty);
        }
        else if (msg == WM_SETTINGCHANGE || msg == WM_DISPLAYCHANGE || msg == WM_DPICHANGED || msg == WM_EXITSIZEMOVE)
        {
            _cachedWindowWorkArea = null;
            ApplyAdaptiveScreenConstraints(isInitialPlacement: false);
        }
        return IntPtr.Zero;
    }

    private void ScheduleDeviceRefresh(int delayMs)
    {
        if (!_isDisposed)
        {
            _deviceRefreshDebouncer.Schedule(TimeSpan.FromMilliseconds(delayMs), () =>
            {
                _audioController.ForceUpdateActiveDevice();
                RefreshDeviceList();
            });
        }
    }

    private void TriggerDevicesChanged()
    {
        ScheduleDeviceRefresh(1000);
    }

    private void LoadSettingsIntoUI()
    {
        AppSettings appSettings = SettingsManager.Load();
        _isReloadingSettings = true;
        try
        {
            cbStartup.IsChecked = appSettings.RunOnStartup;
            cbStartMinimized.IsChecked = appSettings.StartMinimized;
            cbEnableOsd.IsChecked = appSettings.EnableOsd;
            UpdateOsdDurationUiState(appSettings.EnableOsd);
            if (sliderOsdDuration != null)
            {
                sliderOsdDuration.Minimum = UiBehavior.MinimumOsdDuration;
                sliderOsdDuration.Maximum = UiBehavior.MaximumOsdDuration;
                sliderOsdDuration.Value = appSettings.OsdDuration;
            }
            txtOsdDuration.Text = UiBehavior.FormatOsdDuration(appSettings.OsdDuration, CultureInfo.CurrentCulture);
            cbLightMode.IsChecked = appSettings.LightMode;
            if (cbRunAsAdmin != null)
            {
                cbRunAsAdmin.IsChecked = appSettings.RunAsAdmin;
            }
            if (cbSoundFeedback != null)
            {
                cbSoundFeedback.IsChecked = appSettings.PlaySoundFeedback;
            }
            if (sliderSoundVolume != null)
            {
                sliderSoundVolume.Minimum = UiBehavior.MinimumSoundVolume;
                sliderSoundVolume.Maximum = UiBehavior.MaximumSoundVolume;
                sliderSoundVolume.Value = appSettings.SoundVolume;
            }
            if (txtSoundVolume != null)
            {
                txtSoundVolume.Text = UiBehavior.FormatSoundVolume(appSettings.SoundVolume);
            }
            UpdateSoundVolumeUiState(appSettings.PlaySoundFeedback);
            AudioFeedback.SetVolume(appSettings.SoundVolume);
            SetLightMode(appSettings.LightMode);
            DisplayHotkey(appSettings.Hotkey, appSettings.HotkeyModifiers);
            UpdatePowerModeUi(appSettings);
            tbStoragePath.Text = SettingsManager.GetDataFolderPath();
        }
        finally
        {
            _isReloadingSettings = false;
        }

        if (AdminManager.IsRunningAsAdmin())
        {
            tbStatusText.ToolTip = "Administrator Mode Active: Hotkeys enabled over anti-cheat and elevated windows";
        }
        else
        {
            tbStatusText.ToolTip = "Mic Mute Active: In-game hotkeys and OSD ready";
        }

    }

    private void ApplySettingsToRuntime(AppSettings settings)
    {
        _audioController.SyncAllMicrophones = settings.SyncAllMicrophones;
        _audioController.LockMuteState = settings.LockMuteState;
        _audioController.SetTargetDevice(settings.SelectedDeviceId);
        StartupManager.SetStartup(settings.RunOnStartup, settings.RunAsAdmin);
        AdminManager.SetRunAsAdmin(settings.RunAsAdmin);
        _audioController.EndHold();
        _hotkeyManager?.Unregister();
        if (!RegisterGlobalHotkey(settings.Hotkey, settings.HotkeyModifiers))
            throw new InvalidOperationException("The shortcut could not be configured. Choose a different key.");
    }

    private void UpdatePowerModeUi(AppSettings settings)
    {
        if (btnHotkeyMode != null)
        {
            btnHotkeyMode.Content = settings.HoldKeyMode ? "Hold" : "Toggle";
        }
        if (tbHeroHotkeyPrefix != null)
        {
            tbHeroHotkeyPrefix.Text = settings.HoldKeyMode ? "Hold " : "Press ";
        }
        if (tbHeroHotkeySuffix != null)
        {
            tbHeroHotkeySuffix.Text = " to toggle";
        }
        if (tbHotkeySubtitle != null)
        {
            tbHotkeySubtitle.Text = settings.HoldKeyMode ? "Hold key to toggle" : "Global toggle hotkey";
        }
        UpdateOsdPositionUi(settings.OsdPosition);
        if (tbMenuStartupBadge != null)
        {
            tbMenuStartupBadge.Text = settings.StartupMuteMode switch
            {
                1 => "Muted",
                2 => "Live",
                _ => "Keep Last"
            };
        }
        StyleMenuBadge(borderMenuStartupBadge, tbMenuStartupBadge, settings.StartupMuteMode != 0);

        if (tbMenuSyncBadge != null)
        {
            tbMenuSyncBadge.Text = settings.SyncAllMicrophones ? "ON" : "OFF";
        }
        StyleMenuBadge(borderMenuSyncBadge, tbMenuSyncBadge, settings.SyncAllMicrophones);

        if (tbMenuLockBadge != null)
        {
            tbMenuLockBadge.Text = settings.LockMuteState ? "ON" : "OFF";
        }
        StyleMenuBadge(borderMenuLockBadge, tbMenuLockBadge, settings.LockMuteState);
        SetMenuItemName(btnMenuStartupState, "Microphone state at startup", tbMenuStartupBadge);
        SetMenuItemName(btnMenuSyncAllMics, "Sync all microphones", tbMenuSyncBadge);
        SetMenuItemName(btnMenuLockMute, "Mute Lock", tbMenuLockBadge);
        UpdateHeroModeChips(settings);
    }

    private void UpdateOsdPositionUi(string? osdPosition)
    {
        string normalized = SettingsCodec.NormalizeOsdPosition(osdPosition);
        if (btnOsdPosCenter != null) btnOsdPosCenter.Tag = normalized == "Center" ? "Selected" : null;
        if (btnOsdPosBottom != null) btnOsdPosBottom.Tag = normalized == "Bottom" ? "Selected" : null;
        if (btnOsdPosTop != null) btnOsdPosTop.Tag = normalized == "Top" ? "Selected" : null;
        int pillIndex = normalized switch { "Bottom" => 1, "Top" => 2, _ => 0 };
        _settingsWindow?.UpdateOsdPositionPill(pillIndex, animate: _isInitialized && !_isReloadingSettings);
    }

    private void UpdateHeroModeChips(AppSettings settings)
    {
        bool showLock = settings.LockMuteState;
        bool showSync = settings.SyncAllMicrophones;
        if (chipMuteLock != null) chipMuteLock.Visibility = showLock ? Visibility.Visible : Visibility.Collapsed;
        if (chipSyncAllMics != null) chipSyncAllMics.Visibility = showSync ? Visibility.Visible : Visibility.Collapsed;
        if (panelHeroModeChips != null) panelHeroModeChips.Visibility = (showLock || showSync) ? Visibility.Visible : Visibility.Collapsed;
    }

    private static void SetMenuItemName(System.Windows.Controls.Button? item, string label, TextBlock? badge)
    {
        if (item != null) System.Windows.Automation.AutomationProperties.SetName(item, $"{label}: {badge?.Text}");
    }

    private static void StyleMenuBadge(Border? border, TextBlock? text, bool isActive)
    {
        if (border != null)
        {
            border.SetResourceReference(Border.BackgroundProperty, isActive ? "MenuBadgeActiveBgBrush" : "KeycapBgBrush");
            border.SetResourceReference(Border.BorderBrushProperty, isActive ? "MenuBadgeActiveBgBrush" : "KeycapBorderBrush");
        }
        if (text != null)
        {
            text.SetResourceReference(TextBlock.ForegroundProperty, isActive ? "MenuBadgeActiveTextBrush" : "TextGrayBrush");
        }
    }

    private void SettingsManager_SaveFailed(object? sender, string message)
    {
        if (_isDisposed || Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished)
        {
            return;
        }
        try
        {
            Dispatcher.BeginInvoke((Action)delegate
            {
                if (!_isDisposed)
                {
                    ShowTemporaryStatus("Could not save settings: " + message);
                }
            });
        }
        catch (InvalidOperationException)
        {
        }
    }

    private void RefreshDeviceList()
    {
        if (!_isDisposed) _deviceRefreshCoordinator.Request();
    }

    private double MeasureUnscaledContentHeight()
    {
        if (rootBorder != null)
        {
            rootBorder.Measure(new System.Windows.Size(_preferredWidth, double.PositiveInfinity));
            if (double.IsFinite(rootBorder.DesiredSize.Height) && rootBorder.DesiredSize.Height > 0)
            {
                return rootBorder.DesiredSize.Height;
            }
        }

        if (Content is UIElement contentElement)
        {
            contentElement.Measure(new System.Windows.Size(_preferredWidth, double.PositiveInfinity));
            if (double.IsFinite(contentElement.DesiredSize.Height) && contentElement.DesiredSize.Height > 0)
            {
                double safeScale = _currentUiScale > 0 ? _currentUiScale : 1.0;
                return contentElement.DesiredSize.Height / safeScale;
            }
        }

        return 880.0;
    }

    private bool ApplyUiScale(double scale)
    {
        double clampedScale = Math.Clamp(scale, UiBehavior.MinimumUiScale, 1.0);
        bool changed = Math.Abs(_currentUiScale - clampedScale) > 0.0005;
        _currentUiScale = clampedScale;
        if (rootLayoutScaleTransform != null)
        {
            if (Math.Abs(rootLayoutScaleTransform.ScaleX - clampedScale) > 0.0005)
                rootLayoutScaleTransform.ScaleX = clampedScale;
            if (Math.Abs(rootLayoutScaleTransform.ScaleY - clampedScale) > 0.0005)
                rootLayoutScaleTransform.ScaleY = clampedScale;
        }

        if (changed)
        {
            windowScaleHost?.InvalidateMeasure();
            InvalidateMeasure();
        }
        return changed;
    }

    internal void ApplyAdaptiveBounds(DipRect workArea, bool isInitialPlacement)
    {
        double maxAllowedHeight = UiBehavior.CalculateAdaptiveMaxHeight(workArea.Height, UiBehavior.DefaultAdaptiveVerticalMargin);
        if (Math.Abs(MaxHeight - maxAllowedHeight) > 0.5) MaxHeight = maxAllowedHeight;

        double naturalHeight = MeasureUnscaledContentHeight();
        double headroom = (borderWarning == null || borderWarning.Visibility != Visibility.Visible)
            ? UiBehavior.DynamicContentHeightHeadroom
            : 0.0;
        double scale = UiBehavior.CalculateAdaptiveScale(
            workArea,
            _preferredWidth,
            naturalHeight + headroom,
            UiBehavior.DefaultAdaptiveVerticalMargin,
            UiBehavior.DefaultAdaptiveHorizontalMargin,
            UiBehavior.MinimumUiScale);
        bool scaleChanged = ApplyUiScale(scale);

        double scaledWidth = Math.Min(workArea.Width, Math.Ceiling(_preferredWidth * scale));
        double scaledHeight = Math.Min(maxAllowedHeight, Math.Ceiling(naturalHeight * scale));

        if (isInitialPlacement)
        {
            var centered = UiBehavior.CalculateCenteredWindowBounds(
                workArea, scaledWidth, scaledHeight, UiBehavior.DefaultAdaptiveVerticalMargin);
            Width = centered.Width;
            Left = centered.Left;
            Top = centered.Top;
            _hasInitialCentered = !scaleChanged && ActualHeight > 0;
        }
        else
        {
            var clamped = UiBehavior.ClampWindowBoundsToWorkArea(
                workArea, new DipRect(Left, Top, scaledWidth, scaledHeight), UiBehavior.DefaultAdaptiveVerticalMargin);
            Width = clamped.Width;
            Left = clamped.Left;
            Top = clamped.Top;
        }
    }

    private void CbDevices_DropDownOpened(object? sender, EventArgs e)
    {
        if (cbDevices?.Template?.FindName("dropDownBorder", cbDevices) is not Border list) return;
        var move = cbDevices.Template.FindName("dropDownTranslate", cbDevices) as TranslateTransform;
        bool animate = IsLoaded && IsVisible;
        UiMotion.Stop(list, UIElement.OpacityProperty, animate ? 0.0 : 1.0);
        UiMotion.Stop(move, TranslateTransform.YProperty, animate ? -6.0 : 0.0);
        if (!animate) return;

        // The popup window needs one pass to appear; start once its contents are drawn.
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            UiMotion.To(list, UIElement.OpacityProperty, 1.0, UiMotion.Normal);
            UiMotion.To(move, TranslateTransform.YProperty, 0.0, UiMotion.Normal);
        }));
    }

    private void CbDevices_DropDownClosed(object? sender, EventArgs e)
    {
        if (_pendingDeviceList == null) return;
        var pending = _pendingDeviceList;
        _pendingDeviceList = null;
        ApplyDeviceList(pending);
    }

    private void ApplyDeviceList(List<AudioDevice> captureDevices)
    {
        if (_isDisposed) return;

        if (cbDevices != null && cbDevices.IsDropDownOpen)
        {
            _pendingDeviceList = captureDevices;
            return;
        }

        _isUpdatingDeviceList = true;
        try
        {
            if (cbDevices != null)
            {
                var existing = cbDevices.ItemsSource as System.Collections.IEnumerable;
                if (!AreDeviceListsEquivalent(existing, captureDevices))
                {
                    cbDevices.ItemsSource = captureDevices;
                }

                string? currentTargetId = _audioController.CurrentDeviceId;
                AudioDevice? followDefault = string.IsNullOrEmpty(SettingsManager.Load().SelectedDeviceId)
                    ? (cbDevices.ItemsSource as IEnumerable<AudioDevice>)?.FirstOrDefault(d => d.Id.Length == 0)
                    : null;
                if (!string.IsNullOrEmpty(currentTargetId) && followDefault != null)
                {
                    if (!ReferenceEquals(cbDevices.SelectedItem, followDefault)) cbDevices.SelectedItem = followDefault;
                }
                else if (string.IsNullOrEmpty(currentTargetId))
                {
                    if (cbDevices.SelectedItem != null)
                    {
                        cbDevices.SelectedItem = null;
                    }
                }
                else
                {
                    var selected = cbDevices.SelectedItem as AudioDevice;
                    if (selected?.Id != currentTargetId)
                    {
                        var newSelection = (cbDevices.ItemsSource as IEnumerable<AudioDevice>)?.FirstOrDefault(d => d.Id == currentTargetId);
                        if (cbDevices.SelectedItem != newSelection)
                        {
                            cbDevices.SelectedItem = newSelection;
                        }
                    }
                }
            }
        }
        finally { _isUpdatingDeviceList = false; }
    }

    private static bool AreDeviceListsEquivalent(System.Collections.IEnumerable? existing, List<AudioDevice>? incoming)
    {
        if (ReferenceEquals(existing, incoming)) return true;
        if (existing == null || incoming == null) return false;
        var existingList = (existing as IList<AudioDevice>) ?? (existing as IEnumerable<AudioDevice>)?.ToList();
        if (existingList == null) return false;
        if (existingList.Count != incoming.Count) return false;
        for (int i = 0; i < incoming.Count; i++)
        {
            if (existingList[i].Id != incoming[i].Id || existingList[i].Name != incoming[i].Name)
            {
                return false;
            }
        }
        return true;
    }

    private void CbDevices_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_isUpdatingDeviceList && cbDevices.SelectedItem is AudioDevice audioDevice)
        {
            DiagnosticLogger.LogUi($"Selected audio capture device: '{audioDevice.Name}' (ID: {audioDevice.Id})");
            _audioController.SetTargetDevice(audioDevice.Id);
            SettingsManager.Save(SettingsManager.Load() with
            {
                SelectedDeviceId = audioDevice.Id
            });
        }
    }

    private void BtnStateToggle_Click(object sender, RoutedEventArgs e)
    {
        DiagnosticLogger.LogUi("Mute button clicked in UI");
        _audioController.ToggleMute();
    }

    private static readonly SolidColorBrush BrushNoMicCapsuleBg = Freeze(new SolidColorBrush(System.Windows.Media.Color.FromArgb(20, 100, 116, 139)));
    private static readonly SolidColorBrush BrushNoMicCapsuleBorderLight = Freeze(new SolidColorBrush(System.Windows.Media.Color.FromArgb(35, 100, 116, 139)));
    private static readonly SolidColorBrush BrushNoMicCapsuleBorderDark = Freeze(new SolidColorBrush(System.Windows.Media.Color.FromArgb(30, 255, 255, 255)));

    private static readonly System.Windows.Media.Color ColorMutedTextLight = System.Windows.Media.Color.FromRgb(220, 38, 38);
    private static readonly System.Windows.Media.Color ColorMutedTextDark = System.Windows.Media.Color.FromRgb(248, 113, 113);
    private static readonly System.Windows.Media.Color ColorMutedDotLight = System.Windows.Media.Color.FromRgb(220, 38, 38);
    private static readonly System.Windows.Media.Color ColorMutedDotDark = System.Windows.Media.Color.FromRgb(239, 68, 68);
    private static readonly SolidColorBrush BrushMutedTextLight = Freeze(new SolidColorBrush(ColorMutedTextLight));
    private static readonly SolidColorBrush BrushMutedTextDark = Freeze(new SolidColorBrush(ColorMutedTextDark));
    private static readonly SolidColorBrush BrushMutedDotLight = Freeze(new SolidColorBrush(ColorMutedDotLight));
    private static readonly SolidColorBrush BrushMutedDotDark = Freeze(new SolidColorBrush(ColorMutedDotDark));
    private static readonly SolidColorBrush BrushMutedCapsuleBgLight = Freeze(new SolidColorBrush(System.Windows.Media.Color.FromArgb(20, 220, 38, 38)));
    private static readonly SolidColorBrush BrushMutedCapsuleBgDark = Freeze(new SolidColorBrush(System.Windows.Media.Color.FromArgb(24, 239, 68, 68)));
    private static readonly SolidColorBrush BrushMutedCapsuleBorderLight = Freeze(new SolidColorBrush(System.Windows.Media.Color.FromArgb(50, 220, 38, 38)));
    private static readonly SolidColorBrush BrushMutedCapsuleBorderDark = Freeze(new SolidColorBrush(System.Windows.Media.Color.FromArgb(45, 239, 68, 68)));

    private static readonly System.Windows.Media.Color ColorActiveLight = System.Windows.Media.Color.FromRgb(71, 85, 105);
    private static readonly System.Windows.Media.Color ColorActiveDark = System.Windows.Media.Color.FromRgb(244, 244, 245);
    private static readonly SolidColorBrush BrushActiveLight = Freeze(new SolidColorBrush(ColorActiveLight));
    private static readonly SolidColorBrush BrushActiveDark = Freeze(new SolidColorBrush(ColorActiveDark));
    private static readonly SolidColorBrush BrushActiveCapsuleBgLight = Freeze(new SolidColorBrush(System.Windows.Media.Color.FromArgb(24, 71, 85, 105)));
    private static readonly SolidColorBrush BrushActiveCapsuleBgDark = Freeze(new SolidColorBrush(System.Windows.Media.Color.FromArgb(28, 255, 255, 255)));
    private static readonly SolidColorBrush BrushActiveCapsuleBorderLight = Freeze(new SolidColorBrush(System.Windows.Media.Color.FromArgb(42, 71, 85, 105)));
    private static readonly SolidColorBrush BrushActiveCapsuleBorderDark = Freeze(new SolidColorBrush(System.Windows.Media.Color.FromArgb(40, 255, 255, 255)));

    private void UpdateMuteStateUI(bool isMuted)
    {
        bool hasDevice = !string.IsNullOrEmpty(_audioController.CurrentDeviceId);
        btnStateToggle.IsEnabled = hasDevice;
        bool isLight = SettingsManager.Load().LightMode;

        if (!hasDevice)
        {
            _lastDisplayedMuteState = null;
            btnStateToggle.Tag = "Unavailable";
            System.Windows.Automation.AutomationProperties.SetName(btnStateToggle, "No microphone");
            tbStatusText.Text = "NO MICROPHONE";
            tbStatusText.SetResourceReference(TextBlock.ForegroundProperty, "TextDimBrush");
            if (dotStatus != null) dotStatus.Fill = (System.Windows.Media.Brush)FindResource("TextDimBrush");
            if (dotGlowHalo != null) dotGlowHalo.Opacity = 0.0;
            if (borderStatusCapsule != null)
            {
                borderStatusCapsule.Background = BrushNoMicCapsuleBg;
                borderStatusCapsule.BorderThickness = new Thickness(1);
                borderStatusCapsule.BorderBrush = isLight ? BrushNoMicCapsuleBorderLight : BrushNoMicCapsuleBorderDark;
            }
            ShowWarningMessage("No active audio capture devices found.", "");
            ShowWarningSurfaceAnimated();
            return;
        }

        bool stateFlipped = _isInitialized && _lastDisplayedMuteState.HasValue && _lastDisplayedMuteState.Value != isMuted;
        _lastDisplayedMuteState = isMuted;

        btnStateToggle.Tag = isMuted ? "Muted" : "Active";
        System.Windows.Automation.AutomationProperties.SetName(btnStateToggle, isMuted ? "Microphone is muted. Unmute" : "Microphone is live. Mute");
        tbStatusText.Text = isMuted ? "MICROPHONE MUTED" : "MICROPHONE LIVE";

        if (isMuted)
        {
            var mutedDotBrush = isLight ? BrushMutedDotLight : BrushMutedDotDark;
            tbStatusText.Foreground = isLight ? BrushMutedTextLight : BrushMutedTextDark;
            if (dotStatus != null) dotStatus.Fill = mutedDotBrush;
            if (dotGlowHalo != null)
            {
                dotGlowHalo.Fill = mutedDotBrush;
                dotGlowHalo.Opacity = isLight ? 0.30 : 0.50;
            }
            if (borderStatusCapsule != null)
            {
                borderStatusCapsule.Background = isLight ? BrushMutedCapsuleBgLight : BrushMutedCapsuleBgDark;
                borderStatusCapsule.BorderThickness = new Thickness(1);
                borderStatusCapsule.BorderBrush = isLight ? BrushMutedCapsuleBorderLight : BrushMutedCapsuleBorderDark;
            }
        }
        else
        {
            var activeBrush = isLight ? BrushActiveLight : BrushActiveDark;
            tbStatusText.Foreground = activeBrush;
            if (dotStatus != null) dotStatus.Fill = activeBrush;
            if (dotGlowHalo != null)
            {
                dotGlowHalo.Fill = activeBrush;
                dotGlowHalo.Opacity = isLight ? 0.22 : 0.55;
            }
            if (borderStatusCapsule != null)
            {
                borderStatusCapsule.Background = isLight ? BrushActiveCapsuleBgLight : BrushActiveCapsuleBgDark;
                borderStatusCapsule.BorderThickness = new Thickness(1);
                borderStatusCapsule.BorderBrush = isLight ? BrushActiveCapsuleBorderLight : BrushActiveCapsuleBorderDark;
            }
        }

        if (stateFlipped && IsLoaded && IsVisible)
        {
            UiMotion.To(borderStatusCapsule, UIElement.OpacityProperty, 1.0, UiMotion.Normal, from: 0.7);
        }
    }

    private void AudioController_MuteStateChanged(object? sender, MuteStateChangedEventArgs e)
    {
        if (_isDisposed || Dispatcher.HasShutdownStarted) return;
        if (e.ShowOsd && SettingsManager.Load().PlaySoundFeedback)
        {
            AudioFeedback.Play(e.IsMuted);
        }
        Dispatcher.BeginInvoke((Action)delegate
        {
            if (_isDisposed) return;
            _statusDebouncer.Cancel();
            UpdateMuteStateUI(e.IsMuted);
            if (string.IsNullOrEmpty(_audioController.CurrentDeviceId))
            {
                ShowWarningMessage("No active audio capture devices found.", "");
                ShowWarningSurfaceAnimated();
            }
            else
            {
                HideWarningSurfaceAnimated();
            }
            if (_isInitialized)
            {
                AppSettings appSettings = SettingsManager.Load();
                if (appSettings.EnableOsd && e.ShowOsd)
                {
                    OsdWindow.ShowOsd(e.IsMuted, appSettings.OsdDuration);
                }
            }
        });
    }

    private void AudioController_DevicesChanged(object? sender, EventArgs e)
    {
        ScheduleDeviceRefresh(800);
    }

    private void AudioController_WarningNotification(object? sender, string message)
    {
        if (_isDisposed || Dispatcher.HasShutdownStarted) return;
        Dispatcher.BeginInvoke((Action)delegate
        {
            if (_isDisposed) return;
            _statusDebouncer.Cancel();
            if (pathWarningIcon != null) pathWarningIcon.Data = IconWarning;
            tbWarningMessage.Inlines.Clear();
            System.Windows.Media.Brush foreground = (System.Windows.Media.Brush)FindResource("WarningTextBrush");
            tbWarningMessage.Inlines.Add(new Run(message)
            {
                Foreground = foreground
            });
            ShowWarningSurfaceAnimated();
        });
    }

    private void HotkeyManager_HotkeyPressed()
    {
        bool holdMode = SettingsManager.Load().HoldKeyMode;
        DiagnosticLogger.LogHotkey(holdMode ? "Hold shortcut pressed -> Flipping mute until release" : "Global shortcut key triggered -> Toggling mute");
        if (holdMode) _audioController.BeginHold();
        else _audioController.ToggleMute();
    }

    // Harmless outside Hold mode: there is nothing to restore then.
    private void HotkeyManager_HotkeyReleased() => _audioController.EndHold();

    private static T? FindVisualParent<T>(DependencyObject? child) where T : DependencyObject
    {
        while (child != null)
        {
            if (child is T parent) return parent;
            if (child is Visual || child is System.Windows.Media.Media3D.Visual3D)
                child = VisualTreeHelper.GetParent(child);
            else
                child = LogicalTreeHelper.GetParent(child);
        }
        return null;
    }

    private static bool IsDescendantOf(DependencyObject? child, DependencyObject? ancestor)
    {
        if (child == null || ancestor == null) return false;
        DependencyObject? current = child;
        while (current != null)
        {
            if (ReferenceEquals(current, ancestor)) return true;
            if (current is Visual || current is System.Windows.Media.Media3D.Visual3D)
                current = VisualTreeHelper.GetParent(current);
            else
                current = LogicalTreeHelper.GetParent(current);
        }
        return false;
    }

    private void MainWindow_PreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (_isRecordingHotkey)
        {
            Key? mouseKey = e.ChangedButton switch
            {
                MouseButton.Middle => HotkeyManager.MouseMiddleKey,
                MouseButton.XButton1 => HotkeyManager.MouseXButton1Key,
                MouseButton.XButton2 => HotkeyManager.MouseXButton2Key,
                _ => null
            };
            if (mouseKey.HasValue)
            {
                e.Handled = true;
                StopRecordingHotkey(success: true, mouseKey.Value, UiBehavior.WithWindowsKey(System.Windows.Input.Keyboard.Modifiers, System.Windows.Input.Keyboard.IsKeyDown));
                return;
            }
            DependencyObject? dep = e.OriginalSource as DependencyObject;
            if (dep == null || FindVisualParent<System.Windows.Controls.Button>(dep) != btnRecordHotkey)
            {
                StopRecordingHotkey(success: false);
            }
        }

        if (popupAppMenu != null && popupAppMenu.IsOpen)
        {
            if (e.OriginalSource is DependencyObject src && IsDescendantOf(src, borderAppMenu))
            {
                // Click was inside the open app menu popup; let the menu item handle it
                return;
            }

            if (btnAppMenu != null)
            {
                Point p = e.GetPosition(btnAppMenu);
                if (p.X >= 0 && p.X <= btnAppMenu.ActualWidth && p.Y >= 0 && p.Y <= btnAppMenu.ActualHeight)
                {
                    // Click was directly on the app menu toggle button itself; let BtnAppMenu_Click handle it
                    return;
                }
            }

            popupAppMenu.IsOpen = false;
            _lastMenuDismissedByOutsideClickTicks = Environment.TickCount64;
        }
    }

    private void MainWindow_Deactivated(object? sender, EventArgs e)
    {
        if (popupAppMenu != null && popupAppMenu.IsOpen)
        {
            popupAppMenu.IsOpen = false;
        }
    }

    private void MainWindow_LocationChanged(object? sender, EventArgs e)
    {
        if (_isProgrammaticBoundsUpdate) return;
        _cachedWindowWorkArea = null;
        if (popupAppMenu != null && popupAppMenu.IsOpen)
        {
            popupAppMenu.IsOpen = false;
        }
    }

    public void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject dep && FindVisualParent<System.Windows.Controls.Primitives.ButtonBase>(dep) != null)
        {
            return;
        }

        if (popupAppMenu != null && popupAppMenu.IsOpen)
        {
            popupAppMenu.IsOpen = false;
            e.Handled = true;
            return;
        }

        if (_lastMenuDismissedByOutsideClickTicks > 0 && Environment.TickCount64 - _lastMenuDismissedByOutsideClickTicks < 150)
        {
            e.Handled = true;
            return;
        }

        if (e.LeftButton == MouseButtonState.Pressed)
        {
            ReleaseCapture();
            SendMessage(new WindowInteropHelper(this).Handle, WM_NCLBUTTONDOWN, (IntPtr)HTCAPTION, IntPtr.Zero);
        }
    }

    // =========================================================================
    // DaVinci Resolve-style Top-Left App Menu Handlers
    // =========================================================================

    public void BtnAppMenu_Click(object sender, RoutedEventArgs e)
    {
        if (popupAppMenu == null) return;

        if (popupAppMenu.IsOpen)
        {
            if (_isClosingAppMenu) RevealAppMenu(); // clicked again while it was still leaving
            else CloseAppMenuAnimated();
            return;
        }

        // If the popup was just closed by clicking the menu button outside the popup,
        // prevent immediately reopening it.
        if (_lastMenuClosedTicks > 0 && Environment.TickCount64 - _lastMenuClosedTicks < 250)
        {
            return;
        }

        popupAppMenu.IsOpen = true;
    }

    public void BtnSettingsToggle_Click(object sender, RoutedEventArgs e)
    {
        if (_settingsWindow == null || _isDisposed) return;

        if (_settingsWindow.IsSettingsOpen)
        {
            CloseSettingsWindow(immediate: false);
        }
        else
        {
            OpenSettingsWindow();
        }
    }

    internal void OpenSettingsWindow()
    {
        if (_settingsWindow == null || _isDisposed) return;

        if (popupAppMenu != null && popupAppMenu.IsOpen)
        {
            popupAppMenu.IsOpen = false;
        }

        DipRect workArea = GetTargetWorkAreaDip(preferCursorScreen: false)
            ?? new DipRect(0, 0, SystemParameters.WorkArea.Width, SystemParameters.WorkArea.Height);
        double anchorW = ActualWidth > 0 ? ActualWidth : Width;
        double anchorH = ActualHeight > 0 ? ActualHeight : MeasureUnscaledContentHeight() * _currentUiScale;
        DipRect anchorBounds = new DipRect(Left, Top, anchorW, anchorH);

        _settingsWindow.ShowSettings(workArea, anchorBounds);
    }

    internal void CloseSettingsWindow(bool immediate = false)
    {
        _settingsWindow?.HideSettings(immediate);
    }

    private void SettingsWindow_OpenStateChanged(bool isOpen)
    {
        if (btnSettingsToggle != null)
        {
            btnSettingsToggle.Tag = isOpen ? "Open" : null;
        }
        AnimateSettingsGear(isHovered: btnSettingsToggle?.IsMouseOver == true, isOpen: isOpen, isStateToggle: true);
        UiMotion.To(settingsChevronRot, RotateTransform.AngleProperty, isOpen ? 180.0 : 0.0, UiMotion.Normal, animate: IsLoaded && IsVisible);
    }

    private void AnimateSettingsGear(bool isHovered, bool isOpen, bool isStateToggle = false)
    {
        double angle = (isOpen ? 180.0 : 0.0) + (isHovered ? 45.0 : 0.0);
        UiMotion.To(settingsGearRot, RotateTransform.AngleProperty, angle, isStateToggle ? UiMotion.Slow : UiMotion.Normal, animate: IsLoaded && IsVisible);
    }

    public void BtnHotkeyMode_Click(object sender, RoutedEventArgs e)
    {
        if (_isReloadingSettings) return;
        _audioController.EndHold();
        AppSettings current = SettingsManager.Load();
        AppSettings updated = current with { HoldKeyMode = !current.HoldKeyMode };
        SettingsManager.Save(updated);
        UpdatePowerModeUi(updated);
        ShowTemporaryStatus(updated.HoldKeyMode
            ? "Shortcut mode: Hold (Push-to-Talk / Push-to-Mute)."
            : "Shortcut mode: Toggle.");
    }

    private bool _isClosingAppMenu;

    private void CloseAppMenuAnimated(bool immediate = false)
    {
        if (popupAppMenu == null || !popupAppMenu.IsOpen) return;
        bool animate = !immediate && IsLoaded && IsVisible;
        _isClosingAppMenu = animate;
        TurnAppMenuChevron(isOpen: false, animate);
        UiMotion.To(appMenuTranslate, TranslateTransform.YProperty, -4.0, UiMotion.Quick, animate, leaving: true);
        UiMotion.To(borderAppMenu, UIElement.OpacityProperty, 0.0, UiMotion.Quick, animate, leaving: true, finished: () =>
        {
            _isClosingAppMenu = false;
            popupAppMenu.IsOpen = false;
        });
    }

    private void AnimateAppMenuOpenState(bool isOpen)
    {
        bool animate = IsLoaded && IsVisible;
        _isClosingAppMenu = false;
        TurnAppMenuChevron(isOpen, animate);
        if (!isOpen) return;

        UiMotion.Stop(borderAppMenu, UIElement.OpacityProperty, animate ? 0.0 : 1.0);
        UiMotion.Stop(appMenuTranslate, TranslateTransform.YProperty, animate ? -6.0 : 0.0);
        if (!animate) return;
        // The popup window needs one pass to appear; start once its contents are drawn.
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            if (!_isDisposed && popupAppMenu?.IsOpen == true && !_isClosingAppMenu) RevealAppMenu();
        }));
    }

    private void RevealAppMenu()
    {
        _isClosingAppMenu = false;
        TurnAppMenuChevron(isOpen: true, animate: true);
        UiMotion.To(borderAppMenu, UIElement.OpacityProperty, 1.0, UiMotion.Normal);
        UiMotion.To(appMenuTranslate, TranslateTransform.YProperty, 0.0, UiMotion.Normal);
    }

    private void TurnAppMenuChevron(bool isOpen, bool animate) =>
        UiMotion.To(appMenuChevronRot, RotateTransform.AngleProperty, isOpen ? 180.0 : 0.0, UiMotion.Normal, animate);

    public void BtnMenuStartupState_Click(object sender, RoutedEventArgs e)
    {
        AppSettings current = SettingsManager.Load();
        int nextMode = (current.StartupMuteMode + 1) % 3;
        AppSettings updated = current with { StartupMuteMode = nextMode };
        SettingsManager.Save(updated);
        UpdatePowerModeUi(updated);
        ShowTemporaryStatus(nextMode switch
        {
            1 => "Startup mic state: Always Start Muted.",
            2 => "Startup mic state: Always Start Live.",
            _ => "Startup mic state: Keep Last State."
        });
    }

    public void BtnMenuSyncAllMics_Click(object sender, RoutedEventArgs e)
    {
        AppSettings current = SettingsManager.Load();
        bool nextSync = !current.SyncAllMicrophones;
        AppSettings updated = current with { SyncAllMicrophones = nextSync };
        SettingsManager.Save(updated);
        _audioController.SyncAllMicrophones = nextSync;
        if (nextSync && !string.IsNullOrEmpty(_audioController.CurrentDeviceId))
        {
            _audioController.SetMute(_audioController.IsMuted, showOsd: false);
        }
        UpdatePowerModeUi(updated);
        ShowTemporaryStatus(nextSync
            ? "Sync All Microphones enabled."
            : "Sync All Microphones disabled.");
    }

    public void BtnMenuLockMute_Click(object sender, RoutedEventArgs e)
    {
        AppSettings current = SettingsManager.Load();
        bool nextLock = !current.LockMuteState;
        AppSettings updated = current with { LockMuteState = nextLock };
        SettingsManager.Save(updated);
        _audioController.LockMuteState = nextLock;
        UpdatePowerModeUi(updated);
        ShowTemporaryStatus(nextLock
            ? "Mute Lock enabled (external changes blocked)."
            : "Mute Lock disabled.");
    }

    private void ScheduleAutomaticUpdateChecks()
    {
        if (_periodicUpdateTimer != null)
        {
            _periodicUpdateTimer.Stop();
            _periodicUpdateTimer.Tick -= PeriodicUpdateTimer_Tick;
            _periodicUpdateTimer = null;
        }
        try { _updateCts?.Cancel(); } catch { }
        try { _updateCts?.Dispose(); } catch { }
        _updateCts = new CancellationTokenSource();
        CancellationToken ct = _updateCts.Token;

        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(3), ct).ConfigureAwait(false);
                if (!_isDisposed && !ct.IsCancellationRequested)
                {
                    UpdateManager.DeleteAbandonedStages();
                    await CheckForUpdatesAsync(isAutomatic: true, ct).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException)
            {
            }
        });

        _periodicUpdateTimer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher)
        {
            Interval = TimeSpan.FromHours(6)
        };
        _periodicUpdateTimer.Tick += PeriodicUpdateTimer_Tick;
        _periodicUpdateTimer.Start();
    }

    private void PeriodicUpdateTimer_Tick(object? sender, EventArgs e)
    {
        if (!_isDisposed && _updateCts != null && !_updateCts.IsCancellationRequested)
        {
            _ = CheckForUpdatesAsync(isAutomatic: true, _updateCts.Token);
        }
    }

    public void BtnMenuCheckUpdates_Click(object sender, RoutedEventArgs e)
    {
        if (_isDisposed) return;

        if (popupAppMenu != null)
        {
            popupAppMenu.IsOpen = false;
        }

        if (_updatePhase is UpdatePhase.Downloading or UpdatePhase.Verifying or UpdatePhase.Extracting or UpdatePhase.Installing)
        {
            ShowTemporaryStatus("An update is already in progress...");
            return;
        }

        if (_updatePhase == UpdatePhase.Available && _pendingUpdateInfo != null)
        {
            OfferPendingUpdate();
            return;
        }

        ShowTemporaryStatus("Checking GitHub for updates...");
        _manualCheckRequested = true;
        ApplyUpdateVisualState(
            UpdatePhase.Checking,
            "Checking for updates...",
            "Connecting to GitHub Releases",
            percent: -1,
            badgeText: "...",
            badgeActive: false,
            showBanner: true);

        if (System.Windows.Application.Current != null)
        {
            _updateCts ??= new CancellationTokenSource();
            _ = CheckForUpdatesAsync(isAutomatic: false, _updateCts.Token);
        }
    }

    internal void ApplyUpdateVisualState(
        UpdatePhase phase,
        string title,
        string detail,
        double percent,
        string? badgeText = null,
        bool badgeActive = false,
        bool showBanner = false)
    {
        _updatePhase = phase;
        string currentVer = UpdateManager.GetCurrentVersionDisplay();
        bool isBusy = phase is UpdatePhase.Checking or UpdatePhase.Downloading or UpdatePhase.Verifying or UpdatePhase.Extracting or UpdatePhase.Installing;

        // 1. Title bar update indicator dot & tooltip
        if (dotTitleUpdate != null)
        {
            bool showDot = isBusy || phase == UpdatePhase.Available;
            dotTitleUpdate.Visibility = showDot ? Visibility.Visible : Visibility.Collapsed;
            UiMotion.Stop(dotTitleUpdate, UIElement.OpacityProperty, 1.0);
            if (isBusy && IsLoaded && IsVisible)
            {
                UiMotion.Loop(dotTitleUpdate, UIElement.OpacityProperty, new DoubleAnimation(1.0, 0.35, TimeSpan.FromMilliseconds(650))
                {
                    AutoReverse = true,
                    EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
                });
            }
        }

        if (btnAppMenu != null)
        {
            btnAppMenu.ToolTip = phase switch
            {
                UpdatePhase.UpToDate => $"MicMute v{currentVer} — Up to date",
                UpdatePhase.Checking => $"MicMute v{currentVer} — Checking for updates...",
                UpdatePhase.Downloading => $"MicMute v{currentVer} — {title}",
                UpdatePhase.Verifying or UpdatePhase.Extracting or UpdatePhase.Installing => $"MicMute v{currentVer} — {title}",
                UpdatePhase.Available => $"MicMute v{currentVer} — {title}",
                _ => $"MicMute v{currentVer} Menu"
            };
        }

        // 2. App menu update item label, spinning icon, and status badge
        if (tbMenuCheckUpdates != null)
        {
            tbMenuCheckUpdates.Text = phase switch
            {
                UpdatePhase.Checking => "Checking...",
                UpdatePhase.Downloading => title,
                UpdatePhase.Verifying => "Verifying update...",
                UpdatePhase.Extracting => "Preparing update...",
                UpdatePhase.Installing => "Installing update...",
                UpdatePhase.Available when _pendingUpdateInfo != null =>
                    $"Update to v{_pendingUpdateInfo.LatestVersion.Major}.{_pendingUpdateInfo.LatestVersion.Minor}.{_pendingUpdateInfo.LatestVersion.Build}",
                _ => "Check for Updates..."
            };
        }

        if (borderMenuUpdateBadge != null && tbMenuUpdateBadge != null)
        {
            if (string.IsNullOrWhiteSpace(badgeText))
            {
                borderMenuUpdateBadge.Visibility = Visibility.Collapsed;
            }
            else
            {
                borderMenuUpdateBadge.Visibility = Visibility.Visible;
                tbMenuUpdateBadge.Text = badgeText;
                StyleMenuBadge(borderMenuUpdateBadge, tbMenuUpdateBadge, badgeActive);
            }
        }

        Spin(menuUpdateIconRot, isBusy && IsLoaded && IsVisible);
        Spin(updateBannerIconRot, isBusy && showBanner && IsLoaded && IsVisible);

        // 3. Inline progress banner
        if (borderUpdateBanner != null)
        {
            borderUpdateBanner.Visibility = showBanner ? Visibility.Visible : Visibility.Collapsed;
        }
        if (tbUpdateBannerTitle != null)
        {
            tbUpdateBannerTitle.Text = title;
        }
        if (tbUpdateBannerDetail != null)
        {
            tbUpdateBannerDetail.Text = detail;
        }
        if (tbUpdateBannerPercent != null)
        {
            tbUpdateBannerPercent.Text = percent >= 0 ? $"{Math.Round(Math.Clamp(percent, 0, 100)):F0}%" : string.Empty;
        }

        if (borderUpdateProgressFill != null && borderUpdateProgressTrack != null)
        {
            double trackWidth = borderUpdateProgressTrack.ActualWidth > 0 ? borderUpdateProgressTrack.ActualWidth : 356.0;
            UiMotion.Stop(updateProgressIndeterminateTrans, TranslateTransform.XProperty, 0.0);

            if (percent >= 0)
            {
                double clamped = Math.Clamp(percent, 0.0, 100.0);
                borderUpdateProgressFill.Width = trackWidth * (clamped / 100.0);
            }
            else if (isBusy && showBanner)
            {
                double barWidth = Math.Max(48.0, trackWidth * 0.30);
                borderUpdateProgressFill.Width = barWidth;
                if (IsLoaded && IsVisible)
                {
                    UiMotion.Loop(updateProgressIndeterminateTrans, TranslateTransform.XProperty, new DoubleAnimation(-barWidth, trackWidth, TimeSpan.FromMilliseconds(1100))
                    {
                        EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
                    });
                }
            }
            else
            {
                borderUpdateProgressFill.Width = 0;
            }
        }
    }

    private static void Spin(RotateTransform? icon, bool active)
    {
        UiMotion.Stop(icon, RotateTransform.AngleProperty, 0.0);
        if (active) UiMotion.Loop(icon, RotateTransform.AngleProperty, new DoubleAnimation(0, 360, TimeSpan.FromMilliseconds(950)));
    }

    private void StopRepeatingAnimations()
    {
        StopRecordingHotkeyBorderPulse();
        UiMotion.Stop(dotTitleUpdate, UIElement.OpacityProperty, 1.0);
        UiMotion.Stop(menuUpdateIconRot, RotateTransform.AngleProperty, 0.0);
        UiMotion.Stop(updateBannerIconRot, RotateTransform.AngleProperty, 0.0);
        UiMotion.Stop(updateProgressIndeterminateTrans, TranslateTransform.XProperty, 0.0);
    }

    /// <summary>Looks for a newer release. It never downloads or installs anything by itself.</summary>
    private async Task CheckForUpdatesAsync(bool isAutomatic, CancellationToken cancellationToken)
    {
        if (!isAutomatic)
        {
            _manualCheckRequested = true;
        }
        if (Interlocked.CompareExchange(ref _updateCheckInFlight, 1, 0) != 0)
        {
            return;
        }

        try
        {
            if (isAutomatic)
            {
                _ = Dispatcher.BeginInvoke(() =>
                {
                    if (!_isDisposed)
                    {
                        ApplyUpdateVisualState(
                            UpdatePhase.Checking,
                            "Checking for updates...",
                            "Checking GitHub Releases",
                            percent: -1,
                            badgeText: "...",
                            badgeActive: false,
                            showBanner: false);
                    }
                });
            }

            UpdateCheckResult result = await UpdateManager.CheckForUpdateAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
            if (_isDisposed || cancellationToken.IsCancellationRequested) return;

            if (result.Status == UpdateCheckStatus.UpdateAvailable && result.Update != null)
            {
                UpdateInfo update = result.Update;
                _ = Dispatcher.BeginInvoke(() =>
                {
                    if (_isDisposed) return;
                    bool wasRequested = !isAutomatic || _manualCheckRequested;
                    _manualCheckRequested = false;
                    ShowUpdateAvailable(update, wasRequested);
                });
                return;
            }

            _ = Dispatcher.BeginInvoke(() =>
            {
                if (_isDisposed) return;
                bool showManualFeedback = !isAutomatic || _manualCheckRequested;
                _manualCheckRequested = false;

                if (result.Status is UpdateCheckStatus.UpToDate or UpdateCheckStatus.NoReleases)
                {
                    string currentVer = UpdateManager.GetCurrentVersionDisplay();
                    ApplyUpdateVisualState(
                        UpdatePhase.UpToDate,
                        $"Up to date (v{currentVer})",
                        "Latest version installed",
                        percent: 100,
                        badgeText: "Up to date",
                        badgeActive: false,
                        showBanner: false);
                    if (showManualFeedback)
                    {
                        HideWarningSurfaceImmediate();
                        ShowInfoModal(
                            "You're up to date!",
                            $"MicMute v{currentVer} is already the latest version.",
                            "OK");
                    }
                }
                else
                {
                    ApplyUpdateVisualState(
                        UpdatePhase.Failed,
                        "Update check failed",
                        result.Message,
                        percent: -1,
                        badgeText: showManualFeedback ? "Retry" : null,
                        badgeActive: false,
                        showBanner: false);
                    if (showManualFeedback)
                    {
                        ShowTemporaryStatus(result.Message);
                    }
                }
            });
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            DiagnosticLogger.LogError("Update check failed", ex);
            _ = Dispatcher.BeginInvoke(() =>
            {
                if (_isDisposed) return;
                bool wasRequested = !isAutomatic || _manualCheckRequested;
                _manualCheckRequested = false; // otherwise a later automatic check would pop up a message
                ShowUpdateFailure("Update check failed: " + ex.Message, announce: wasRequested);
            });
        }
        finally
        {
            Interlocked.Exchange(ref _updateCheckInFlight, 0);
        }
    }

    private static string DisplayVersion(Version version) => $"{version.Major}.{version.Minor}.{version.Build}";

    internal void ShowUpdateAvailable(UpdateInfo update, bool askNow)
    {
        _pendingUpdateInfo = update;
        string remoteDisplay = DisplayVersion(update.LatestVersion);
        ApplyUpdateVisualState(
            UpdatePhase.Available,
            $"Update v{remoteDisplay} available",
            $"v{UpdateManager.GetCurrentVersionDisplay()} → v{remoteDisplay}",
            percent: -1,
            badgeText: "NEW",
            badgeActive: true,
            showBanner: false);
        if (askNow)
        {
            OfferPendingUpdate();
            return;
        }
        ShowTemporaryStatus($"MicMute v{remoteDisplay} is available. Open the MicMute menu to install it.");
        UpdateFound?.Invoke(this, remoteDisplay);
    }

    /// <summary>Asks before downloading and installing the update that was found.</summary>
    internal void OfferPendingUpdate(bool? canInstall = null)
    {
        if (_isDisposed || _pendingUpdateInfo is not UpdateInfo update || _updatePhase != UpdatePhase.Available) return;
        string remoteDisplay = DisplayVersion(update.LatestVersion);
        if (!(canInstall ?? UpdateManager.CanSelfUpdate()))
        {
            ShowTemporaryStatus($"Update available: v{remoteDisplay} on GitHub Releases!");
            return;
        }
        string size = update.AssetSizeBytes > 0 ? $" ({update.AssetSizeBytes / 1048576.0:F1} MB)" : string.Empty;
        ShowConfirmationModal(
            $"Install MicMute v{remoteDisplay}?",
            $"You have v{UpdateManager.GetCurrentVersionDisplay()}. MicMute will download the update{size}, verify it and restart.\n\nYour microphone stays muted or live, exactly as it is now.",
            "Install",
            () => _ = InstallUpdateAsync(update));
    }

    private void ShowUpdateFailure(string message, bool announce)
    {
        ApplyUpdateVisualState(
            UpdatePhase.Failed,
            "Update failed",
            message,
            percent: -1,
            badgeText: announce ? "Retry" : null,
            badgeActive: false,
            showBanner: false);
        if (announce) ShowTemporaryStatus(message);
    }

    private async Task InstallUpdateAsync(UpdateInfo update)
    {
        if (Interlocked.CompareExchange(ref _updateCheckInFlight, 1, 0) != 0) return;
        try
        {
            CancellationToken token = (_updateCts ??= new CancellationTokenSource()).Token;
            await DownloadAndInstallUpdateAsync(update, UpdateManager.GetCurrentVersionDisplay(), DisplayVersion(update.LatestVersion), token);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            bool declined = ex is System.ComponentModel.Win32Exception { NativeErrorCode: 1223 }; // the UAC prompt was declined
            if (!declined) DiagnosticLogger.LogError("Installing the update failed", ex);
            if (_isDisposed) return;
            if (declined)
            {
                ShowUpdateAvailable(update, askNow: false);
                ShowTemporaryStatus("Update cancelled. Nothing was changed.");
            }
            else ShowUpdateFailure("Update failed: " + ex.Message, announce: true);
        }
        finally
        {
            Interlocked.Exchange(ref _updateCheckInFlight, 0);
        }
    }

    private async Task DownloadAndInstallUpdateAsync(
        UpdateInfo update,
        string localDisplay,
        string remoteDisplay,
        CancellationToken cancellationToken)
    {
        var progress = new Progress<UpdateProgress>(p =>
        {
            if (_isDisposed) return;
            _ = Dispatcher.BeginInvoke(() =>
            {
                if (_isDisposed) return;
                string badge = p.Phase == UpdatePhase.Downloading && p.Percent >= 0
                    ? $"{Math.Round(p.Percent):F0}%"
                    : "...";
                ApplyUpdateVisualState(
                    p.Phase,
                    p.StatusText,
                    $"Updating v{localDisplay} → v{remoteDisplay}",
                    p.Percent,
                    badgeText: badge,
                    badgeActive: true,
                    showBanner: true);
            });
        });

        _ = Dispatcher.BeginInvoke(() =>
        {
            if (_isDisposed) return;
            ApplyUpdateVisualState(
                UpdatePhase.Downloading,
                $"Downloading v{remoteDisplay}...",
                $"Updating v{localDisplay} → v{remoteDisplay}",
                percent: 0,
                badgeText: "0%",
                badgeActive: true,
                showBanner: true);
        });

        string stagedExePath = await UpdateManager.DownloadAndStageUpdateAsync(
            update,
            progress,
            cancellationToken: cancellationToken).ConfigureAwait(false);

        bool launched = false;
        try
        {
            // Wait briefly if the user is actively recording a hotkey or answering a confirmation modal
            while (!_isDisposed && !cancellationToken.IsCancellationRequested)
            {
                bool busyInteracting = await Dispatcher.InvokeAsync(() =>
                    _isRecordingHotkey || (borderModalOverlay != null && borderModalOverlay.Visibility == Visibility.Visible));
                if (!busyInteracting) break;
                await Task.Delay(400, cancellationToken).ConfigureAwait(false);
            }

            if (_isDisposed || cancellationToken.IsCancellationRequested) return;
            await Dispatcher.InvokeAsync(() => launched = RestartIntoUpdate(stagedExePath, localDisplay, remoteDisplay));
        }
        finally
        {
            if (!launched) UpdateManager.DiscardStagedUpdate(stagedExePath);
        }
    }

    private bool RestartIntoUpdate(string stagedExePath, string localDisplay, string remoteDisplay)
    {
        if (_isDisposed) return false;
        ApplyUpdateVisualState(
            UpdatePhase.Installing,
            $"Installing v{remoteDisplay}...",
            "Restarting MicMute to finish update",
            percent: 100,
            badgeText: "...",
            badgeActive: true,
            showBanner: true);
        SettingsManager.Flush();

        bool shouldShowWindow = this.IsVisible && this.WindowState != WindowState.Minimized;
        if (!UpdateManager.LaunchStagedUpdater(stagedExePath, AdminManager.GetExecutablePath(), shouldShowWindow, localDisplay))
        {
            ShowUpdateFailure("Could not launch updater. Please retry.", announce: true);
            return false;
        }
        (System.Windows.Application.Current as App)?.RequestExitForUpdate();
        return true;
    }

    public void BtnMenuAbout_Click(object sender, RoutedEventArgs e)
    {
        if (popupAppMenu != null)
        {
            popupAppMenu.IsOpen = false;
        }

        string versionText = UpdateManager.GetCurrentVersionDisplay();
        ShowInfoModal(
            "About MicMute",
            $"MicMute v{versionText}\n\n" +
            "An ultra-light Windows 11 utility for instant global microphone mute control — featuring customizable keyboard and mouse hotkeys, a crisp on-screen HUD, acoustic audio chimes, multi-mic sync, and mute lock.\n\n" +
            "github.com/youssefhazem3-dot/MicMute",
            "OK");
    }

    public void MinimizeButton_Click(object sender, RoutedEventArgs e)
    {
        MinimizeWithAnimation();
    }

    public void MinimizeWithAnimation()
    {
        if (popupAppMenu != null)
        {
            popupAppMenu.IsOpen = false;
        }
        CloseSettingsWindow(immediate: true);
        if (_isMinimizing) return;
        if (_fade == null || !IsVisible)
        {
            WindowState = WindowState.Minimized;
            return;
        }
        _isMinimizing = true;
        _fade.Hide(() =>
        {
            _isMinimizing = false;
            WindowState = WindowState.Minimized; // stays invisible until restored, so Windows never shows a stale frame
        });
    }

    /// <summary>Fades the window out and leaves MicMute running in the tray.</summary>
    internal void HideToTray()
    {
        if (_fade == null || !IsVisible || WindowState == WindowState.Minimized)
        {
            Hide();
            return;
        }
        _isMinimizing = true;
        _fade.Hide(() =>
        {
            _isMinimizing = false;
            Hide();
            _fade.Reset();
        });
    }

    /// <summary>Keeps the window open when it is asked for while it is still fading out.</summary>
    internal void CancelMinimize()
    {
        if (!_isMinimizing) return;
        _isMinimizing = false;
        _fade?.Show(appearing: false, default);
    }

    private void MainWindow_StateChanged(object? sender, EventArgs e)
    {
        if (_isOpeningFromTray) return;
        if (WindowState == WindowState.Normal)
        {
            _isMinimizing = false;
            _fade?.Show(appearing: true, ContentOffset);
        }
        else if (WindowState == WindowState.Minimized)
        {
            CloseSettingsWindow(immediate: true);
        }
    }

    public void CenterOnScreen()
    {
        try
        {
            _cachedWindowWorkArea = null;
            ApplyAdaptiveScreenConstraints(isInitialPlacement: true);
        }
        catch (Exception ex)
        {
            DiagnosticLogger.LogError("CenterOnScreen failed", ex);
        }
    }

    public void PlayOpenFromTrayAnimation(System.Drawing.Point? trayPixelPoint = null)
    {
        if (_isOpeningFromTray) return;
        _isOpeningFromTray = true;
        _isMinimizing = false;
        try
        {
            _fade?.Prepare();
            this.WindowState = WindowState.Normal;
            CenterOnScreen();
            this.UpdateLayout();
            if (!this.IsVisible) WindowFade.Present(this);
            this.Activate();
            this.Focus();
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd != IntPtr.Zero) SetForegroundWindow(hwnd);
        }
        finally
        {
            _isOpeningFromTray = false;
        }
        _fade?.Show(appearing: true, ContentOffset);
    }

    public void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void BtnRecordHotkey_Click(object sender, RoutedEventArgs e)
    {
        if (_isRecordingHotkey)
        {
            StopRecordingHotkey(success: false, Key.None, ModifierKeys.None);
        }
        else
        {
            StartRecordingHotkey();
        }
    }

    internal void StartRecordingHotkey()
    {
        _audioController.EndHold(); // its key-up will no longer be seen
        _hotkeyManager?.Unregister();
        _isRecordingHotkey = true;
        btnRecordHotkey.Content = "Cancel";
        tbHotkey.Text = "Press keys...";
        tbHotkey.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
        if (tbHeroHotkey != null) tbHeroHotkey.Text = "...";
        ApplyRecordingHotkeyBorderPulse();
        PreviewKeyDown -= MainWindow_PreviewKeyDown;
        PreviewKeyDown += MainWindow_PreviewKeyDown;
    }

    private void StopRecordingHotkeyBorderPulse()
    {
        if (_recordingPulseBrush == null) return;
        UiMotion.Stop(_recordingPulseBrush, SolidColorBrush.ColorProperty, _recordingPulseBrush.Color);
        _recordingPulseBrush = null;
    }

    private void ApplyRecordingHotkeyBorderPulse()
    {
        StopRecordingHotkeyBorderPulse();
        if (borderHotkey == null) return;
        System.Windows.Media.Color accent = TryFindResource("AccentColor") is System.Windows.Media.Color themeAccent
            ? themeAccent
            : (SettingsManager.Load().LightMode
                ? System.Windows.Media.Color.FromRgb(71, 85, 105)
                : System.Windows.Media.Color.FromRgb(255, 255, 255));
        SolidColorBrush pulseBrush = new SolidColorBrush(accent);
        _recordingPulseBrush = pulseBrush;
        borderHotkey.BorderBrush = pulseBrush;
        if (IsLoaded && IsVisible)
        {
            UiMotion.Loop(pulseBrush, SolidColorBrush.ColorProperty, new ColorAnimation(
                accent,
                System.Windows.Media.Color.FromArgb(80, accent.R, accent.G, accent.B),
                TimeSpan.FromMilliseconds(600))
            {
                AutoReverse = true,
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
            });
        }
    }

    protected override void OnDeactivated(EventArgs e)
    {
        if (_isRecordingHotkey) StopRecordingHotkey(success: false);
        base.OnDeactivated(e);
    }

    private void StopRecordingHotkey(bool success, Key key = Key.None, ModifierKeys modifiers = ModifierKeys.None)
    {
        _isRecordingHotkey = false;
        StopRecordingHotkeyBorderPulse();
        btnRecordHotkey.Content = "Record";
        if (borderHotkey != null)
        {
            borderHotkey.SetResourceReference(Border.BorderBrushProperty, "KeycapBorderBrush");
        }
        PreviewKeyDown -= MainWindow_PreviewKeyDown;
        AppSettings appSettings = SettingsManager.Load();
        if (success && key != Key.None)
        {
            if (RegisterGlobalHotkey(key, modifiers))
            {
                SettingsManager.Save(appSettings with
                {
                    Hotkey = key,
                    HotkeyModifiers = modifiers
                });
                DisplayHotkey(key, modifiers);
                ShowTemporaryStatus("Shortcut changed successfully.");
            }
            else
            {
                ShowTemporaryStatus("That shortcut could not be configured. Try a different key.");
                // Restore previous working hotkey so the app is not left without any hotkey
                RegisterGlobalHotkey(appSettings.Hotkey, appSettings.HotkeyModifiers);
                DisplayHotkey(appSettings.Hotkey, appSettings.HotkeyModifiers);
            }
        }
        else
        {
            // Restore previous working hotkey on cancel
            RegisterGlobalHotkey(appSettings.Hotkey, appSettings.HotkeyModifiers);
            DisplayHotkey(appSettings.Hotkey, appSettings.HotkeyModifiers);
        }
    }

    private void MainWindow_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        e.Handled = true;
        Key key = UiBehavior.ResolvePressedKey(e.Key, e.SystemKey, e.ImeProcessedKey, e.DeadCharProcessedKey);
        if (key == Key.Escape)
        {
            StopRecordingHotkey(success: false);
            return;
        }
        ModifierKeys modifiers = UiBehavior.WithWindowsKey(System.Windows.Input.Keyboard.Modifiers, System.Windows.Input.Keyboard.IsKeyDown);
        if (key == Key.LeftCtrl || key == Key.RightCtrl ||
            key == Key.LeftAlt || key == Key.RightAlt ||
            key == Key.LeftShift || key == Key.RightShift ||
            key == Key.LWin || key == Key.RWin)
        {
            string modifierText = FormatHotkeyText(Key.None, modifiers);
            tbHotkey.Text = modifierText;
            if (tbHeroHotkey != null) tbHeroHotkey.Text = modifierText;
        }
        else if (key == Key.Tab || key == Key.Enter || key == Key.Space || key == Key.Back || key == Key.Capital)
        {
            if (modifiers == ModifierKeys.None)
            {
                ShowTemporaryStatus("Single key '" + key + "' cannot be used alone. Combine with Ctrl, Alt, or Shift.");
                return;
            }
            StopRecordingHotkey(success: true, key, modifiers);
        }
        else
        {
            StopRecordingHotkey(success: true, key, modifiers);
        }
    }

    private bool RegisterGlobalHotkey(Key key, ModifierKeys modifiers)
    {
        if (_hotkeyManager == null)
        {
            return false;
        }
        return _hotkeyManager.Register(key, modifiers);
    }

    internal void DisplayHotkey(Key key, ModifierKeys modifiers)
    {
        string hotkeyText = FormatHotkeyText(key, modifiers);
        if (tbHotkey != null)
        {
            tbHotkey.Text = hotkeyText;
            tbHotkey.SetResourceReference(TextBlock.ForegroundProperty, "KeycapTextBrush");
        }
        if (tbHeroHotkey != null)
        {
            tbHeroHotkey.Text = hotkeyText;
        }
    }

    private string FormatHotkeyText(Key key, ModifierKeys modifiers)
        => UiBehavior.FormatHotkeyText(key, modifiers);

    private void ShowWarningSurfaceAnimated()
    {
        if (borderWarning == null) return;
        bool animate = IsLoaded && IsVisible;
        bool appearing = borderWarning.Visibility != Visibility.Visible;
        borderWarning.Visibility = Visibility.Visible;
        if (animate && appearing)
        {
            UiMotion.Stop(borderWarning, UIElement.OpacityProperty, 0.0);
            UiMotion.Stop(warningTranslate, TranslateTransform.YProperty, 6.0);
            // Let the window grow to its new height first, while the message is still invisible.
            int sequence = ++_warningSequenceId;
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                if (!_isDisposed && sequence == _warningSequenceId) Reveal(true);
            }));
            return;
        }
        Reveal(animate);

        void Reveal(bool animated)
        {
            UiMotion.To(borderWarning, UIElement.OpacityProperty, 1.0, UiMotion.Normal, animated);
            UiMotion.To(warningTranslate, TranslateTransform.YProperty, 0.0, UiMotion.Normal, animated);
        }
    }

    private void HideWarningSurfaceImmediate() => HideWarningSurface(animate: false);

    private void HideWarningSurface(bool animate)
    {
        _isTemporaryStatusActive = false;
        if (borderWarning == null || borderWarning.Visibility != Visibility.Visible) return;
        _warningSequenceId++;
        UiMotion.To(borderWarning, UIElement.OpacityProperty, 0.0, UiMotion.Quick, animate, leaving: true, finished: () =>
        {
            borderWarning.Visibility = Visibility.Collapsed;
            UiMotion.Stop(borderWarning, UIElement.OpacityProperty, 1.0);
            UiMotion.Stop(warningTranslate, TranslateTransform.YProperty, 0.0);
        });
    }

    private void HideWarningSurfaceAnimated() => HideWarningSurface(animate: IsLoaded && IsVisible);

    internal void ShowTemporaryStatus(string message)
    {
        if (_isDisposed) return;
        _isTemporaryStatusActive = true;
        if (pathWarningIcon != null)
        {
            bool isWarning = message.StartsWith("Could not", StringComparison.OrdinalIgnoreCase) ||
                             message.Contains("cannot", StringComparison.OrdinalIgnoreCase) ||
                             message.Contains("cancelled", StringComparison.OrdinalIgnoreCase) ||
                             message.Contains("different key", StringComparison.OrdinalIgnoreCase) ||
                             message.Contains("error", StringComparison.OrdinalIgnoreCase) ||
                             message.Contains("failed", StringComparison.OrdinalIgnoreCase);
            pathWarningIcon.Data = isWarning ? IconWarning : IconCheck;
        }
        tbWarningMessage.Inlines.Clear();
        tbWarningMessage.Inlines.Add(new Run(message));
        ShowWarningSurfaceAnimated();
        _statusDebouncer.Schedule(TimeSpan.FromSeconds(3), () =>
        {
            if (string.IsNullOrEmpty(_audioController.CurrentDeviceId))
            {
                ShowWarningMessage("No active audio capture devices found.", "");
                ShowWarningSurfaceAnimated();
            }
            else
            {
                HideWarningSurfaceAnimated();
            }
        });
    }

    private void CbStartup_Checked(object sender, RoutedEventArgs e)
    {
        if (_isInitialized && !_isReloadingSettings)
        {
            bool runAsAdmin = cbRunAsAdmin?.IsChecked == true || SettingsManager.Load().RunAsAdmin;
            bool applied = StartupManager.SetStartup(runOnStartup: true, runAsAdmin: runAsAdmin);
            SettingsManager.Save(SettingsManager.Load() with
            {
                RunOnStartup = true
            });
            if (!applied) ShowTemporaryStatus("Could not add MicMute to Windows startup.");
        }
    }

    private void CbStartup_Unchecked(object sender, RoutedEventArgs e)
    {
        if (_isInitialized && !_isReloadingSettings)
        {
            bool applied = StartupManager.SetStartup(runOnStartup: false);
            SettingsManager.Save(SettingsManager.Load() with
            {
                RunOnStartup = false
            });
            if (!applied) ShowTemporaryStatus("Could not remove MicMute from Windows startup. Try again as administrator.");
        }
    }

    private void CbStartMinimized_Checked(object sender, RoutedEventArgs e)
    {
        if (_isInitialized && !_isReloadingSettings)
        {
            SettingsManager.Save(SettingsManager.Load() with
            {
                StartMinimized = true
            });
        }
    }

    private void CbStartMinimized_Unchecked(object sender, RoutedEventArgs e)
    {
        if (_isInitialized && !_isReloadingSettings)
        {
            SettingsManager.Save(SettingsManager.Load() with
            {
                StartMinimized = false
            });
        }
    }

    private void ShowWarningMessage(string labelText, string micName)
    {
        _isTemporaryStatusActive = false;
        if (pathWarningIcon != null)
        {
            pathWarningIcon.Data = IconWarning;
        }
        tbWarningMessage.Inlines.Clear();
        tbWarningMessage.Inlines.Add(new Run(labelText));
        if (!string.IsNullOrEmpty(micName))
        {
            tbWarningMessage.Inlines.Add(new Run(" " + micName)
            {
                FontWeight = FontWeights.SemiBold
            });
        }
    }

    private void CbLightMode_Checked(object sender, RoutedEventArgs e)
    {
        if (_isInitialized && !_isReloadingSettings)
        {
            SettingsManager.Save(SettingsManager.Load() with
            {
                LightMode = true
            });
            SetLightMode(isLight: true);
            (System.Windows.Application.Current as App)?.UpdateTrayIconState();
        }
    }

    private void CbLightMode_Unchecked(object sender, RoutedEventArgs e)
    {
        if (_isInitialized && !_isReloadingSettings)
        {
            SettingsManager.Save(SettingsManager.Load() with
            {
                LightMode = false
            });
            SetLightMode(isLight: false);
            (System.Windows.Application.Current as App)?.UpdateTrayIconState();
        }
    }

    private void CbRunAsAdmin_Checked(object sender, RoutedEventArgs e)
    {
        if (!_isInitialized || _isReloadingSettings) return;
        bool success = AdminManager.SetRunAsAdmin(true);
        if (!success && !AdminManager.IsRunAsAdminConfigured())
        {
            _isReloadingSettings = true;
            cbRunAsAdmin.IsChecked = false;
            _isReloadingSettings = false;
            ShowTemporaryStatus("Could not enable Administrator mode: registry access denied.");
            return;
        }
        var currentSettings = SettingsManager.Load();
        SettingsManager.Save(currentSettings with { RunAsAdmin = true });
        StartupManager.SetStartup(currentSettings.RunOnStartup, runAsAdmin: true);

        if (!AdminManager.IsRunningAsAdmin())
        {
            ShowConfirmationModal(
                "Restart as Administrator",
                "Run as Administrator has been enabled for elevated windows and game hotkey support.\n\nWould you like to restart MicMute as Administrator now to apply it immediately?",
                "Restart Now",
                () =>
                {
                    if (!AdminManager.RestartAsAdmin(keepMicState: true))
                    {
                        ShowTemporaryStatus("Restart was cancelled or could not be completed.");
                    }
                });
        }
    }

    private void CbRunAsAdmin_Unchecked(object sender, RoutedEventArgs e)
    {
        if (!_isInitialized || _isReloadingSettings) return;
        bool success = AdminManager.SetRunAsAdmin(false);
        if (!success && AdminManager.IsRunAsAdminConfigured())
        {
            _isReloadingSettings = true;
            cbRunAsAdmin.IsChecked = true;
            _isReloadingSettings = false;
            ShowTemporaryStatus("Could not disable Administrator mode: registry access denied.");
            return;
        }
        var currentSettings = SettingsManager.Load();
        SettingsManager.Save(currentSettings with { RunAsAdmin = false });
        StartupManager.SetStartup(currentSettings.RunOnStartup, runAsAdmin: false);
    }

    private void CbSoundFeedback_Checked(object sender, RoutedEventArgs e)
    {
        if (!_isInitialized || _isReloadingSettings) return;
        SettingsManager.Save(SettingsManager.Load() with { PlaySoundFeedback = true });
        UpdateSoundVolumeUiState(true);
    }

    private void CbSoundFeedback_Unchecked(object sender, RoutedEventArgs e)
    {
        if (!_isInitialized || _isReloadingSettings) return;
        SettingsManager.Save(SettingsManager.Load() with { PlaySoundFeedback = false });
        UpdateSoundVolumeUiState(false);
    }

    private void UpdateSoundVolumeUiState(bool soundFeedbackEnabled)
        => SetPanelDimmedState(panelSoundVolume, soundFeedbackEnabled);

    private void SliderSoundVolume_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        _isPointerInteractingWithVolumeSlider = false;
        if (!_soundVolumeChangedDuringDrag) return;
        _soundVolumeChangedDuringDrag = false;
        if (!_isInitialized || _isReloadingSettings || sliderSoundVolume == null) return;
        if (!SettingsManager.Load().PlaySoundFeedback) return;
        int volume = (int)Math.Round(sliderSoundVolume.Value);
        if (volume <= 0) return;
        _volumeAudioDebouncer.Cancel();
        AudioFeedback.SetVolume(volume);
        AudioFeedback.Play(isMuted: false);
    }

    public void BtnTitleTheme_Click(object sender, RoutedEventArgs e)
    {
        if (cbLightMode != null)
        {
            cbLightMode.IsChecked = !cbLightMode.IsChecked;
        }
    }

    private static Dictionary<string, object> GetOrBuildThemeResources(bool isLight)
    {
        ref Dictionary<string, object>? cache = ref isLight ? ref _cachedLightTheme : ref _cachedDarkTheme;
        if (cache != null) return cache;

        static SolidColorBrush Solid(byte r, byte g, byte b) => Freeze(new SolidColorBrush(System.Windows.Media.Color.FromRgb(r, g, b)));
        static SolidColorBrush Alpha(byte a, byte r, byte g, byte b) => Freeze(new SolidColorBrush(System.Windows.Media.Color.FromArgb(a, r, g, b)));

        System.Windows.Media.Color accentColor = isLight
            ? System.Windows.Media.Color.FromRgb(71, 85, 105)
            : System.Windows.Media.Color.FromRgb(255, 255, 255);
        SolidColorBrush themeGlyphBrush = isLight ? Solid(55, 65, 81) : Solid(255, 255, 255);

        var heroLensMuted = new RadialGradientBrush
        {
            Center = new Point(0.35, 0.25),
            GradientOrigin = new Point(0.35, 0.25),
            RadiusX = 0.65,
            RadiusY = 0.65
        };
        heroLensMuted.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromRgb(248, 113, 113), 0.0));
        heroLensMuted.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromRgb(239, 68, 68), 0.40));
        heroLensMuted.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromRgb(220, 38, 38), 0.75));
        heroLensMuted.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromRgb(185, 28, 28), 1.0));

        var heroGlowMuted = new RadialGradientBrush
        {
            Center = new Point(0.5, 0.40),
            GradientOrigin = new Point(0.5, 0.30),
            RadiusX = 0.5,
            RadiusY = 0.5
        };
        heroGlowMuted.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromArgb(64, 239, 68, 68), 0.0));
        heroGlowMuted.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromArgb(21, 239, 68, 68), 0.5));
        heroGlowMuted.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromArgb(0, 239, 68, 68), 1.0));

        var dict = new Dictionary<string, object>(38)
        {
            ["AccentColor"] = accentColor,
            ["AccentBrush"] = Freeze(new SolidColorBrush(accentColor)),
            ["AccentHoverBrush"] = isLight ? Alpha(18, 71, 85, 105) : Alpha(34, 255, 255, 255),
            ["TitleTextBrush"] = themeGlyphBrush,
            ["TextWhiteBrush"] = themeGlyphBrush,
            ["SquircleIconBrush"] = themeGlyphBrush,
            ["KeycapTextBrush"] = themeGlyphBrush,
            ["StatusCapsuleTextBrush"] = themeGlyphBrush,
            ["StatusDotBrush"] = themeGlyphBrush,
            ["WarningTextBrush"] = themeGlyphBrush,
            ["HeroLensMutedBrush"] = Freeze(heroLensMuted),
            ["HeroGlowMutedBrush"] = Freeze(heroGlowMuted),
        };

        if (isLight)
        {
            dict["WindowBgBrush"] = Freeze(new LinearGradientBrush(
                System.Windows.Media.Color.FromArgb(174, 248, 249, 250),
                System.Windows.Media.Color.FromArgb(174, 233, 236, 239),
                new Point(0.0, 0.0), new Point(1.0, 1.0)));
            dict["CaptionButtonHoverBrush"] = Alpha(18, 0, 0, 0);
            dict["CaptionButtonPressedBrush"] = Alpha(35, 0, 0, 0);
            dict["CardBgBrush"] = Alpha(180, 255, 255, 255);
            dict["InputBgBrush"] = Solid(244, 244, 245);
            dict["TitleBarBgBrush"] = Alpha(0, 255, 255, 255);
            dict["TextGrayBrush"] = Solid(107, 114, 128);
            dict["TextDimBrush"] = Solid(156, 163, 175);
            dict["BorderBrush"] = Alpha(28, 0, 0, 0);
            dict["DividerBrush"] = Alpha(18, 0, 0, 0);

            dict["ToggleOnBrush"] = Solid(71, 85, 105);
            dict["ToggleOffBrush"] = Solid(207, 210, 216);
            dict["ToggleKnobBrush"] = Solid(255, 255, 255);
            dict["ToggleKnobActiveBrush"] = Solid(255, 255, 255);

            dict["SliderTrackBrush"] = Solid(71, 85, 105);
            dict["SliderTrackEmptyBrush"] = Solid(228, 228, 231);
            dict["SliderTrackBorderBrush"] = Solid(212, 212, 216);
            dict["SliderThumbBgBrush"] = Solid(255, 255, 255);
            dict["SliderThumbBorderBrush"] = Solid(71, 85, 105);

            dict["JewelRingBgBrush"] = Freeze(new LinearGradientBrush(
                System.Windows.Media.Color.FromArgb(180, 255, 255, 255),
                System.Windows.Media.Color.FromArgb(120, 244, 244, 245),
                new Point(0.0, 0.0), new Point(1.0, 1.0)));
            dict["JewelRingBorderBrush"] = Alpha(180, 255, 255, 255);

            var heroLensLight = new RadialGradientBrush
            {
                Center = new Point(0.35, 0.25),
                GradientOrigin = new Point(0.35, 0.25),
                RadiusX = 0.65,
                RadiusY = 0.65
            };
            heroLensLight.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromRgb(108, 122, 142), 0.0));
            heroLensLight.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromRgb(85, 99, 120), 0.35));
            heroLensLight.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromRgb(71, 85, 105), 0.70));
            heroLensLight.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromRgb(55, 67, 83), 1.0));
            dict["HeroLensActiveBrush"] = Freeze(heroLensLight);

            var heroGlowLight = new RadialGradientBrush
            {
                Center = new Point(0.5, 0.40),
                GradientOrigin = new Point(0.5, 0.30),
                RadiusX = 0.5,
                RadiusY = 0.5
            };
            heroGlowLight.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromArgb(35, 71, 85, 105), 0.0));
            heroGlowLight.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromArgb(12, 71, 85, 105), 0.5));
            heroGlowLight.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromArgb(0, 71, 85, 105), 1.0));
            dict["HeroGlowActiveBrush"] = Freeze(heroGlowLight);
            dict["HeroIconActiveBrush"] = Solid(255, 255, 255);

            dict["SquircleBgBrush"] = Alpha(14, 0, 0, 0);
            dict["SquircleBorderBrush"] = Alpha(24, 0, 0, 0);

            dict["KeycapBgBrush"] = Solid(244, 244, 245);
            dict["KeycapBorderBrush"] = Solid(228, 228, 231);

            dict["StatusCapsuleBgBrush"] = Alpha(24, 71, 85, 105);
            dict["StatusCapsuleBorderBrush"] = Alpha(42, 71, 85, 105);

            dict["WarningBgBrush"] = Alpha(12, 0, 0, 0);
            dict["WarningBorderBrush"] = Alpha(22, 0, 0, 0);

            dict["ScrollBarThumbBrush"] = Alpha(40, 0, 0, 0);
            dict["ScrollBarThumbHoverBrush"] = Alpha(70, 0, 0, 0);

            dict["MenuBadgeActiveBgBrush"] = Solid(71, 85, 105);
            dict["MenuBadgeActiveTextBrush"] = Solid(255, 255, 255);

            dict["ModalScrimBrush"] = Alpha(120, 15, 23, 42);
            dict["ModalCardBgBrush"] = Solid(255, 255, 255);
            dict["ModalTopHighlightBrush"] = Alpha(204, 255, 255, 255);
            dict["DangerBtnBgBrush"] = Alpha(24, 220, 38, 38);
            dict["DangerBtnHoverBgBrush"] = Alpha(42, 220, 38, 38);
            dict["DangerBtnPressedBgBrush"] = Alpha(60, 220, 38, 38);
            dict["DangerBtnBorderBrush"] = Alpha(128, 220, 38, 38);
            dict["DangerBtnTextBrush"] = Solid(220, 38, 38);
        }
        else
        {
            dict["WindowBgBrush"] = Freeze(new LinearGradientBrush(
                System.Windows.Media.Color.FromArgb(242, 24, 24, 27),
                System.Windows.Media.Color.FromArgb(242, 9, 9, 11),
                new Point(0.0, 0.0), new Point(1.0, 1.0)));
            dict["CaptionButtonHoverBrush"] = Alpha(24, 255, 255, 255);
            dict["CaptionButtonPressedBrush"] = Alpha(48, 255, 255, 255);
            dict["CardBgBrush"] = Alpha(20, 255, 255, 255);
            dict["InputBgBrush"] = Solid(24, 24, 27);
            dict["TitleBarBgBrush"] = Alpha(0, 0, 0, 0);
            dict["TextGrayBrush"] = Solid(193, 193, 204);
            dict["TextDimBrush"] = Solid(136, 136, 146);
            dict["BorderBrush"] = Alpha(32, 255, 255, 255);
            dict["DividerBrush"] = Alpha(20, 255, 255, 255);

            dict["ToggleOnBrush"] = Solid(244, 244, 245);
            dict["ToggleOffBrush"] = Solid(69, 69, 77);
            dict["ToggleKnobBrush"] = Solid(228, 228, 231);
            dict["ToggleKnobActiveBrush"] = Solid(24, 24, 27);

            dict["SliderTrackBrush"] = Solid(184, 192, 204);
            dict["SliderTrackEmptyBrush"] = Solid(39, 39, 42);
            dict["SliderTrackBorderBrush"] = Solid(63, 63, 70);
            dict["SliderThumbBgBrush"] = Solid(255, 255, 255);
            dict["SliderThumbBorderBrush"] = Solid(24, 24, 27);

            dict["JewelRingBgBrush"] = Freeze(new LinearGradientBrush(
                System.Windows.Media.Color.FromArgb(34, 255, 255, 255),
                System.Windows.Media.Color.FromArgb(5, 255, 255, 255),
                new Point(0.0, 0.0), new Point(1.0, 1.0)));
            dict["JewelRingBorderBrush"] = Alpha(60, 255, 255, 255);

            var heroLensDark = new RadialGradientBrush
            {
                Center = new Point(0.35, 0.25),
                GradientOrigin = new Point(0.35, 0.25),
                RadiusX = 0.65,
                RadiusY = 0.65
            };
            heroLensDark.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromRgb(255, 255, 255), 0.0));
            heroLensDark.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromRgb(228, 228, 231), 0.45));
            heroLensDark.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromRgb(212, 212, 216), 0.85));
            heroLensDark.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromRgb(193, 193, 204), 1.0));
            dict["HeroLensActiveBrush"] = Freeze(heroLensDark);

            var heroGlowDark = new RadialGradientBrush
            {
                Center = new Point(0.5, 0.40),
                GradientOrigin = new Point(0.5, 0.30),
                RadiusX = 0.5,
                RadiusY = 0.5
            };
            heroGlowDark.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromArgb(65, 255, 255, 255), 0.0));
            heroGlowDark.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromArgb(20, 255, 255, 255), 0.5));
            heroGlowDark.GradientStops.Add(new GradientStop(System.Windows.Media.Color.FromArgb(0, 255, 255, 255), 1.0));
            dict["HeroGlowActiveBrush"] = Freeze(heroGlowDark);
            dict["HeroIconActiveBrush"] = Solid(24, 24, 27);

            dict["SquircleBgBrush"] = Alpha(20, 255, 255, 255);
            dict["SquircleBorderBrush"] = Alpha(32, 255, 255, 255);

            dict["KeycapBgBrush"] = Solid(39, 39, 42);
            dict["KeycapBorderBrush"] = Solid(63, 63, 70);

            dict["StatusCapsuleBgBrush"] = Alpha(28, 255, 255, 255);
            dict["StatusCapsuleBorderBrush"] = Alpha(40, 255, 255, 255);

            dict["WarningBgBrush"] = Alpha(20, 255, 255, 255);
            dict["WarningBorderBrush"] = Alpha(32, 255, 255, 255);

            dict["ScrollBarThumbBrush"] = Alpha(36, 255, 255, 255);
            dict["ScrollBarThumbHoverBrush"] = Alpha(65, 255, 255, 255);

            dict["MenuBadgeActiveBgBrush"] = Solid(228, 228, 231);
            dict["MenuBadgeActiveTextBrush"] = Solid(24, 24, 27);

            dict["ModalScrimBrush"] = Alpha(184, 6, 6, 9);
            dict["ModalCardBgBrush"] = Solid(28, 28, 32);
            dict["ModalTopHighlightBrush"] = Alpha(38, 255, 255, 255);
            dict["DangerBtnBgBrush"] = Alpha(34, 239, 68, 68);
            dict["DangerBtnHoverBgBrush"] = Alpha(56, 239, 68, 68);
            dict["DangerBtnPressedBgBrush"] = Alpha(76, 239, 68, 68);
            dict["DangerBtnBorderBrush"] = Alpha(120, 248, 113, 113);
            dict["DangerBtnTextBrush"] = Solid(248, 113, 113);
        }

        cache = dict;
        return dict;
    }

    internal void SetLightMode(bool isLight)
    {
        if (popupAppMenu != null && popupAppMenu.IsOpen)
        {
            popupAppMenu.IsOpen = false;
        }

        int transitionVersion = ++_themeTransitionVersion;
        bool animateTransition = UiMotion.Enabled && IsLoaded && IsVisible && ActualWidth > 0 && rootBorder != null && themeTransitionOverlay != null;
        if (animateTransition)
        {
            _settingsWindow?.CaptureThemeSnapshotIfVisible();
            try
            {
                var dpi = VisualTreeHelper.GetDpi(this);
                int pixelW = Math.Max(1, (int)Math.Ceiling(rootBorder!.ActualWidth * dpi.DpiScaleX));
                int pixelH = Math.Max(1, (int)Math.Ceiling(rootBorder!.ActualHeight * dpi.DpiScaleY));
                var rtb = new RenderTargetBitmap(pixelW, pixelH, dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
                rtb.Render(rootBorder);
                rtb.Freeze();

                var imgBrush = new ImageBrush(rtb);
                imgBrush.Freeze();
                UiMotion.Stop(themeTransitionOverlay, UIElement.OpacityProperty, 1.0);
                themeTransitionOverlay!.Fill = imgBrush;
                themeTransitionOverlay.Visibility = Visibility.Visible;
            }
            catch
            {
                // Edge cases / headless fallback
            }
        }

        var theme = GetOrBuildThemeResources(isLight);
        foreach (var kv in theme)
        {
            Resources[kv.Key] = kv.Value;
        }

        var themeGlyphBrush = (System.Windows.Media.Brush)theme["TitleTextBrush"];
        if (pathTitleTheme != null)
        {
            pathTitleTheme.Fill = themeGlyphBrush;
            pathTitleTheme.Data = isLight ? MoonIconGeometry : SunIconGeometry;
        }
        if (titleBarIcon != null)
        {
            titleBarIcon.Fill = themeGlyphBrush;
        }
        if (btnMin != null)
        {
            btnMin.Foreground = themeGlyphBrush;
        }
        if (btnCls != null)
        {
            btnCls.Foreground = themeGlyphBrush;
        }
        if (txtOsdDuration != null)
        {
            txtOsdDuration.CaretBrush = themeGlyphBrush;
        }
        if (txtSoundVolume != null)
        {
            txtSoundVolume.CaretBrush = themeGlyphBrush;
        }

        if (popupAppMenu != null)
        {
            popupAppMenu.Resources = this.Resources;
        }
        _settingsWindow?.SyncThemeResources(this.Resources);

        if (_isRecordingHotkey)
        {
            ApplyRecordingHotkeyBorderPulse();
        }

        if (_audioController != null)
        {
            UpdateMuteStateUI(_audioController.IsMuted);
        }
        OsdWindow.UpdateVisibleTheme(isLight);

        if (animateTransition && themeTransitionOverlay != null)
        {
            // Flush layout and resource changes synchronously under the opaque snapshot overlay
            // so both MainWindow and SettingsWindow settle their new theme before crossfade clocks start.
            UpdateLayout();
            _settingsWindow?.PrepareThemeCrossfadeIfVisible();

            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                if (_isDisposed || transitionVersion != _themeTransitionVersion) return;
                _settingsWindow?.PlayThemeCrossfadeIfVisible();
                UiMotion.To(themeIconRot, RotateTransform.AngleProperty, 0.0, UiMotion.Slow, from: -90.0);
                UiMotion.To(themeTransitionOverlay, UIElement.OpacityProperty, 0.0, UiMotion.Slow, from: 1.0, finished: ClearThemeOverlay);
            }));
        }
        else
        {
            UiMotion.Stop(themeIconRot, RotateTransform.AngleProperty, 0.0);
        }
    }

    private void ClearThemeOverlay()
    {
        _themeTransitionVersion++;
        if (themeTransitionOverlay == null) return;
        UiMotion.Stop(themeTransitionOverlay, UIElement.OpacityProperty, 0.0);
        themeTransitionOverlay.Visibility = Visibility.Collapsed;
        themeTransitionOverlay.Fill = null;
    }

    private void CbEnableOsd_Checked(object sender, RoutedEventArgs e)
    {
        if (_isInitialized && !_isReloadingSettings)
        {
            SettingsManager.Save(SettingsManager.Load() with
            {
                EnableOsd = true
            });
        }
        UpdateOsdDurationUiState(true);
    }

    private void CbEnableOsd_Unchecked(object sender, RoutedEventArgs e)
    {
        if (_isInitialized && !_isReloadingSettings)
        {
            SettingsManager.Save(SettingsManager.Load() with
            {
                EnableOsd = false
            });
        }
        OsdWindow.HideOsd();
        UpdateOsdDurationUiState(false);
    }

    public void BtnOsdPosCenter_Click(object sender, RoutedEventArgs e) => SelectOsdPosition("Center");
    public void BtnOsdPosBottom_Click(object sender, RoutedEventArgs e) => SelectOsdPosition("Bottom");
    public void BtnOsdPosTop_Click(object sender, RoutedEventArgs e) => SelectOsdPosition("Top");

    internal void SelectOsdPosition(string position)
    {
        if (_isReloadingSettings) return;
        string normalized = SettingsCodec.NormalizeOsdPosition(position);
        AppSettings current = SettingsManager.Load();
        AppSettings updated = string.Equals(current.OsdPosition, normalized, StringComparison.Ordinal)
            ? current
            : current with { OsdPosition = normalized };
        if (!ReferenceEquals(updated, current))
        {
            SettingsManager.Save(updated);
            ShowTemporaryStatus($"OSD position: {normalized}.");
        }
        UpdatePowerModeUi(updated);
        if (IsLoaded && IsVisible && updated.EnableOsd)
        {
            OsdWindow.ShowOsd(_audioController.IsMuted, updated.OsdDuration);
        }
    }

    private void UpdateOsdDurationUiState(bool enableOsd)
        => SetPanelDimmedState(panelOsdDuration, enableOsd);

    private void SetPanelDimmedState(Grid? panel, bool enabled)
    {
        if (panel == null) return;
        panel.IsEnabled = enabled;
        UiMotion.To(panel, UIElement.OpacityProperty, enabled ? 1.0 : 0.45, UiMotion.Normal, animate: panel.IsLoaded && panel.IsVisible && !_isReloadingSettings);
    }

    private void SliderOsdDuration_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isInitialized && !_isReloadingSettings && !_isUpdatingOsdTextFromSlider)
        {
            double rounded = Math.Round(e.NewValue, 1);
            if (txtOsdDuration != null && !txtOsdDuration.IsFocused)
            {
                _isUpdatingOsdTextFromSlider = true;
                txtOsdDuration.Text = UiBehavior.FormatOsdDuration(rounded, CultureInfo.CurrentCulture);
                _isUpdatingOsdTextFromSlider = false;
            }
            AppSettings current = SettingsManager.Load();
            if (Math.Abs(current.OsdDuration - rounded) > 0.001)
            {
                SettingsManager.Save(current with
                {
                    OsdDuration = rounded
                });
            }
        }
    }

    private void TxtOsdDuration_LostFocus(object sender, RoutedEventArgs e)
    {
        CommitOsdDurationText();
    }

    private void TxtOsdDuration_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            CommitOsdDurationText();
            this.Focus();
        }
        else if (e.Key == Key.Escape)
        {
            e.Handled = true;
            double restoreVal = _osdDurationBeforeEdit ?? SettingsManager.Load().OsdDuration;
            SettingsManager.Save(SettingsManager.Load() with { OsdDuration = restoreVal });
            _isUpdatingOsdTextFromSlider = true;
            sliderOsdDuration.Value = restoreVal;
            txtOsdDuration.Text = UiBehavior.FormatOsdDuration(restoreVal, CultureInfo.CurrentCulture);
            _isUpdatingOsdTextFromSlider = false;
            _osdDurationBeforeEdit = null;
            this.Focus();
        }
    }

    private void TxtOsdDuration_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_isInitialized && !_isReloadingSettings && !_isUpdatingOsdTextFromSlider)
        {
            if (_osdDurationBeforeEdit == null)
            {
                _osdDurationBeforeEdit = SettingsManager.Load().OsdDuration;
            }
            if (UiBehavior.TryParseOsdDuration(txtOsdDuration.Text, CultureInfo.CurrentCulture, out var result))
            {
                SettingsManager.Save(SettingsManager.Load() with
                {
                    OsdDuration = result
                });
                _isUpdatingOsdTextFromSlider = true;
                sliderOsdDuration.Value = result;
                _isUpdatingOsdTextFromSlider = false;
            }
        }
    }

    private void CommitOsdDurationText()
    {
        _osdDurationBeforeEdit = null;
        if (UiBehavior.TryParseAnyNumber(txtOsdDuration.Text, out double anyVal))
        {
            double clamped = Math.Clamp(anyVal, UiBehavior.MinimumOsdDuration, UiBehavior.MaximumOsdDuration);
            SettingsManager.Save(SettingsManager.Load() with
            {
                OsdDuration = clamped
            });
            _isUpdatingOsdTextFromSlider = true;
            sliderOsdDuration.Value = clamped;
            txtOsdDuration.Text = UiBehavior.FormatOsdDuration(clamped, CultureInfo.CurrentCulture);
            _isUpdatingOsdTextFromSlider = false;
        }
        else
        {
            AppSettings appSettings = SettingsManager.Load();
            _isUpdatingOsdTextFromSlider = true;
            txtOsdDuration.Text = UiBehavior.FormatOsdDuration(appSettings.OsdDuration, CultureInfo.CurrentCulture);
            _isUpdatingOsdTextFromSlider = false;
        }
    }

    private void SliderSoundVolume_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isInitialized && !_isReloadingSettings && !_isUpdatingSoundVolumeTextFromSlider)
        {
            int volume = (int)Math.Round(e.NewValue);
            if (txtSoundVolume != null && !txtSoundVolume.IsFocused)
            {
                _isUpdatingSoundVolumeTextFromSlider = true;
                txtSoundVolume.Text = UiBehavior.FormatSoundVolume(volume);
                _isUpdatingSoundVolumeTextFromSlider = false;
            }
            AppSettings current = SettingsManager.Load();
            if (current.SoundVolume != volume)
            {
                if (_isPointerInteractingWithVolumeSlider)
                {
                    _soundVolumeChangedDuringDrag = true;
                }
                SettingsManager.Save(current with { SoundVolume = volume });
            }
            _volumeAudioDebouncer.Schedule(TimeSpan.FromMilliseconds(35), () => AudioFeedback.SetVolume(volume));
        }
    }

    private void TxtSoundVolume_LostFocus(object sender, RoutedEventArgs e)
    {
        CommitSoundVolumeText();
    }

    private void TxtSoundVolume_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            CommitSoundVolumeText();
            this.Focus();
        }
        else if (e.Key == Key.Escape)
        {
            e.Handled = true;
            AppSettings current = SettingsManager.Load();
            int restoreVal = _soundVolumeBeforeEdit ?? current.SoundVolume;
            SettingsManager.Save(current with { SoundVolume = restoreVal });
            _volumeAudioDebouncer.Cancel();
            AudioFeedback.SetVolume(restoreVal);
            _isUpdatingSoundVolumeTextFromSlider = true;
            sliderSoundVolume.Value = restoreVal;
            txtSoundVolume.Text = UiBehavior.FormatSoundVolume(restoreVal);
            _isUpdatingSoundVolumeTextFromSlider = false;
            _soundVolumeBeforeEdit = null;
            this.Focus();
        }
    }

    private void TxtSoundVolume_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_isInitialized && !_isReloadingSettings && !_isUpdatingSoundVolumeTextFromSlider)
        {
            _soundVolumeBeforeEdit ??= SettingsManager.Load().SoundVolume;
            if (UiBehavior.TryParseSoundVolume(txtSoundVolume.Text, out var result))
            {
                SettingsManager.Save(SettingsManager.Load() with { SoundVolume = result });
                _volumeAudioDebouncer.Schedule(TimeSpan.FromMilliseconds(35), () => AudioFeedback.SetVolume(result));
                _isUpdatingSoundVolumeTextFromSlider = true;
                sliderSoundVolume.Value = result;
                _isUpdatingSoundVolumeTextFromSlider = false;
            }
        }
    }

    private void CommitSoundVolumeText()
    {
        _soundVolumeBeforeEdit = null;
        string candidate = txtSoundVolume.Text.Trim().TrimEnd('%').Trim();
        if (int.TryParse(candidate, NumberStyles.Integer, CultureInfo.InvariantCulture, out int anyInt) ||
            int.TryParse(candidate, NumberStyles.Integer, CultureInfo.CurrentCulture, out anyInt))
        {
            int clamped = Math.Clamp(anyInt, UiBehavior.MinimumSoundVolume, UiBehavior.MaximumSoundVolume);
            AppSettings current = SettingsManager.Load();
            if (current.SoundVolume != clamped) SettingsManager.Save(current with { SoundVolume = clamped });
            _volumeAudioDebouncer.Cancel();
            AudioFeedback.SetVolume(clamped);
            _isUpdatingSoundVolumeTextFromSlider = true;
            sliderSoundVolume.Value = clamped;
            txtSoundVolume.Text = UiBehavior.FormatSoundVolume(clamped);
            _isUpdatingSoundVolumeTextFromSlider = false;
        }
        else
        {
            AppSettings appSettings = SettingsManager.Load();
            _isUpdatingSoundVolumeTextFromSlider = true;
            txtSoundVolume.Text = UiBehavior.FormatSoundVolume(appSettings.SoundVolume);
            _isUpdatingSoundVolumeTextFromSlider = false;
        }
    }

    public void BtnOpenDataFolder_Click(object sender, RoutedEventArgs e)
    {
        try { SettingsManager.OpenDataFolderInExplorer(); }
        catch (Exception ex) { ShowTemporaryStatus("Could not open data folder: " + ex.Message); }
    }

    public void BtnChangeDataFolder_Click(object sender, RoutedEventArgs e)
    {
        using (FolderBrowserDialog fbd = new FolderBrowserDialog())
        {
            fbd.Description = "Select preferred folder to store MicMute settings and cache:";
            fbd.SelectedPath = SettingsManager.GetDataFolderPath();
            if (fbd.ShowDialog() == System.Windows.Forms.DialogResult.OK && !string.IsNullOrWhiteSpace(fbd.SelectedPath))
            {
                try
                {
                    SettingsManager.SetCustomDataFolder(fbd.SelectedPath);
                    tbStoragePath.Text = SettingsManager.GetDataFolderPath();
                    ShowTemporaryStatus("Data folder updated to: " + fbd.SelectedPath);
                }
                catch (Exception ex)
                {
                    ShowTemporaryStatus("Could not change data folder: " + ex.Message);
                }
            }
        }
    }

    public void BtnResetSettings_Click(object sender, RoutedEventArgs e)
    {
        ShowConfirmationModal(
            "Reset Settings",
            "Are you sure you want to reset all settings to factory defaults?",
            "Reset",
            ExecuteResetSettings,
            isDanger: true);
    }

    private void ExecuteResetSettings()
    {
        try
        {
            if (_isRecordingHotkey) StopRecordingHotkey(false);
            SettingsManager.ResetAllSettings();
            AppSettings defaultSettings = SettingsManager.Load();
            LoadSettingsIntoUI();
            ApplySettingsToRuntime(defaultSettings);
            RefreshDeviceList(); // the default microphone may differ from the one that was selected
            (System.Windows.Application.Current as App)?.UpdateTrayIconState();
            ShowTemporaryStatus("Settings have been reset to factory defaults.");
        }
        catch (Exception ex) { ShowTemporaryStatus("Settings reset could not be completed: " + ex.Message); }
    }

    internal void ShowInfoModal(string title, string message, string dismissLabel = "OK")
    {
        if (borderModalOverlay == null || tbModalTitle == null || tbModalMessage == null || btnModalConfirm == null)
        {
            return;
        }

        _pendingModalConfirmAction = null;
        tbModalTitle.Text = title;
        tbModalMessage.Text = message;
        btnModalConfirm.Content = dismissLabel;
        btnModalConfirm.Style = (Style)FindResource("SecondaryActionButtonStyle");

        if (btnModalCancel != null)
        {
            btnModalCancel.Visibility = Visibility.Collapsed;
        }
        Grid.SetColumn(btnModalConfirm, 0);
        Grid.SetColumnSpan(btnModalConfirm, 3);

        PresentModalOverlay();
        btnModalConfirm.Focus();
    }

    internal void ShowConfirmationModal(string title, string message, string confirmLabel, Action onConfirm, bool isDanger = false)
    {
        if (_settingsWindow != null && _settingsWindow.IsVisible && _settingsWindow.IsActive)
        {
            _settingsWindow.ShowConfirmationModal(title, message, confirmLabel, onConfirm, isDanger);
            return;
        }

        if (borderModalOverlay == null || tbModalTitle == null || tbModalMessage == null || btnModalConfirm == null)
        {
            onConfirm();
            return;
        }

        _pendingModalConfirmAction = onConfirm;
        tbModalTitle.Text = title;
        tbModalMessage.Text = message;
        btnModalConfirm.Content = confirmLabel;
        btnModalConfirm.Style = (Style)FindResource(isDanger ? "DangerActionButtonStyle" : "SecondaryActionButtonStyle");

        if (btnModalCancel != null)
        {
            btnModalCancel.Visibility = Visibility.Visible;
        }
        Grid.SetColumn(btnModalConfirm, 2);
        Grid.SetColumnSpan(btnModalConfirm, 1);

        PresentModalOverlay();
        btnModalCancel?.Focus();
    }

    private void PresentModalOverlay()
    {
        if (borderModalOverlay == null) return;

        // Collapse any transient bottom status toast before presenting the modal so the
        // SizeToContent window height stays fixed and the centered modal never shifts vertically.
        if (_isTemporaryStatusActive)
        {
            HideWarningSurfaceImmediate();
        }
        if (contentScrollViewer != null)
        {
            contentScrollViewer.IsEnabled = false;
        }
        UiModal.Show(borderModalOverlay, modalCardMove, animate: IsLoaded && IsVisible);
    }

    internal void CloseConfirmationModal(bool immediate = false)
    {
        _pendingModalConfirmAction = null;
        if (contentScrollViewer != null)
        {
            contentScrollViewer.IsEnabled = true;
        }
        UiModal.Hide(borderModalOverlay, animate: !immediate && IsLoaded && IsVisible);
    }

    private void MainWindow_ModalPreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape && popupAppMenu != null && popupAppMenu.IsOpen)
        {
            CloseAppMenuAnimated();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Escape
            && (borderModalOverlay == null || borderModalOverlay.Visibility != Visibility.Visible)
            && _settingsWindow != null && _settingsWindow.IsSettingsOpen)
        {
            CloseSettingsWindow(immediate: false);
            e.Handled = true;
            return;
        }

        if (borderModalOverlay != null && borderModalOverlay.Visibility == Visibility.Visible)
        {
            if (e.Key == Key.Escape)
            {
                CloseConfirmationModal();
                e.Handled = true;
            }
            else if (e.Key == Key.Tab)
            {
                if (btnModalCancel != null && btnModalCancel.Visibility == Visibility.Visible && btnModalConfirm != null)
                {
                    if (btnModalCancel.IsKeyboardFocusWithin)
                    {
                        btnModalConfirm.Focus();
                    }
                    else
                    {
                        btnModalCancel.Focus();
                    }
                    e.Handled = true;
                }
                else if (btnModalConfirm != null)
                {
                    btnModalConfirm.Focus();
                    e.Handled = true;
                }
            }
        }
    }

    public void BtnModalCancel_Click(object sender, RoutedEventArgs e)
    {
        CloseConfirmationModal();
    }

    public void BtnModalConfirm_Click(object sender, RoutedEventArgs e)
    {
        Action? action = _pendingModalConfirmAction;
        CloseConfirmationModal(immediate: true);
        action?.Invoke();
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        _isMinimizing = false;
        CloseAppMenuAnimated(immediate: true);
        CloseSettingsWindow(immediate: true);
        CloseConfirmationModal(immediate: true);
        ClearThemeOverlay();
        _fade?.Reset();
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        _isDisposed = true;
        if (_isRecordingHotkey)
        {
            _isRecordingHotkey = false;
            PreviewKeyDown -= MainWindow_PreviewKeyDown;
        }
        StopRepeatingAnimations();
        ClearThemeOverlay();
        CloseAppMenuAnimated(immediate: true);
        CloseConfirmationModal(immediate: true);
        if (_settingsWindow != null)
        {
            _settingsWindow.OpenStateChanged -= SettingsWindow_OpenStateChanged;
            _settingsWindow.ForceClose();
        }
        if (_periodicUpdateTimer != null)
        {
            _periodicUpdateTimer.Stop();
            _periodicUpdateTimer.Tick -= PeriodicUpdateTimer_Tick;
            _periodicUpdateTimer = null;
        }
        try { _updateCts?.Cancel(); } catch { }
        try { _updateCts?.Dispose(); } catch { }
        _updateCts = null;
        _deviceRefreshDebouncer.Dispose();
        _statusDebouncer.Dispose();
        _volumeAudioDebouncer.Dispose();
        _deviceRefreshCoordinator.Dispose();
        SettingsManager.SaveFailed -= SettingsManager_SaveFailed;
        _audioController.MuteStateChanged -= AudioController_MuteStateChanged;
        _audioController.DevicesChanged -= AudioController_DevicesChanged;
        _audioController.WarningNotification -= AudioController_WarningNotification;
        TaskbarCreated = null;
        UpdateFound = null;

        if (cbDevices != null && _dropDownOpenHandler != null)
        {
            System.ComponentModel.DependencyPropertyDescriptor.FromProperty(System.Windows.Controls.ComboBox.IsDropDownOpenProperty, typeof(System.Windows.Controls.ComboBox))
                ?.RemoveValueChanged(cbDevices, _dropDownOpenHandler);
            _dropDownOpenHandler = null;
        }

        try
        {
            DetachWindowHooksAndIcons(new WindowInteropHelper(this).Handle);
        }
        catch (Exception ex) { DiagnosticLogger.LogError("Error clearing window icons", ex); }

        base.OnClosed(e);
        if (_hotkeyManager != null)
        {
            _hotkeyManager.HotkeyPressed -= HotkeyManager_HotkeyPressed;
            _hotkeyManager.HotkeyReleased -= HotkeyManager_HotkeyReleased;
            _hotkeyManager.Dispose();
            _hotkeyManager = null;
        }
        try
        {
            _icoSmall?.Dispose();
            _icoSmall = null;
            _hIconSmall = IntPtr.Zero;

            _icoBig?.Dispose();
            _icoBig = null;
            _hIconBig = IntPtr.Zero;
        }
        catch (Exception ex) { DiagnosticLogger.LogError("Error disposing window icons", ex); }
    }
}
