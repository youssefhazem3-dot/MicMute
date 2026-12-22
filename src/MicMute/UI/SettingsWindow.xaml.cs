using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace MicMute;

public partial class SettingsWindow : Window
{
    private const int WM_NCLBUTTONDOWN = 0xA1;
    private const int HTCAPTION = 0x2;

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool ReleaseCapture();

    private readonly MainWindow _ownerWindow;
    private bool _contentLoaded;
    private bool _allowForceClose;
    private double _preferredWidth = 412.0;
    private double _currentUiScale = 1.0;
    private int _openedSideDirection = 1; // +1 = opened to right of owner, -1 = opened to left
    private int _selectedOsdPosIndex;
    private Action? _pendingModalConfirmAction;

    /// <summary>The content slides this far into place. It stays inside the 14px margin, so nothing is cut off.</summary>
    internal const double ContentOffset = 8.0;
    private WindowFade? _fade;

    internal Grid? settingsScaleHost;
    internal ScaleTransform? settingsLayoutScaleTransform;
    internal Border? settingsRootBorder;
    internal System.Windows.Shapes.Rectangle? settingsThemeOverlay;
    internal ScrollViewer settingsScrollViewer = null!;
    internal Border? borderSettingsTitleBar;
    internal System.Windows.Controls.Button? btnSettingsClose;

    internal System.Windows.Controls.CheckBox cbEnableOsd = null!;
    internal Grid? panelOsdDuration;
    internal Slider sliderOsdDuration = null!;
    internal Border? borderOsdDurationKeycap;
    internal System.Windows.Controls.TextBox txtOsdDuration = null!;
    internal Grid? gridOsdPosition;
    internal Border? borderOsdPosPill;
    internal TranslateTransform? osdPosPillTranslate;
    internal System.Windows.Controls.Button? btnOsdPosCenter;
    internal System.Windows.Controls.Button? btnOsdPosBottom;
    internal System.Windows.Controls.Button? btnOsdPosTop;

    internal System.Windows.Controls.CheckBox cbSoundFeedback = null!;
    internal Grid? panelSoundVolume;
    internal Slider sliderSoundVolume = null!;
    internal Border? borderSoundVolumeKeycap;
    internal System.Windows.Controls.TextBox txtSoundVolume = null!;

    internal System.Windows.Controls.CheckBox cbStartup = null!;
    internal System.Windows.Controls.CheckBox cbStartMinimized = null!;
    internal System.Windows.Controls.CheckBox cbRunAsAdmin = null!;

    internal System.Windows.Controls.Button btnOpenFolder = null!;
    internal System.Windows.Controls.Button btnChangeFolder = null!;
    internal System.Windows.Controls.Button btnResetData = null!;
    internal TextBlock tbStoragePath = null!;

    internal Border? borderSettingsModalOverlay;
    internal Border? borderSettingsModalCard;
    internal TranslateTransform? settingsModalCardMove;
    internal TextBlock? tbSettingsModalTitle;
    internal TextBlock? tbSettingsModalMessage;
    internal System.Windows.Controls.Button? btnSettingsModalCancel;
    internal System.Windows.Controls.Button? btnSettingsModalConfirm;

    internal double CurrentUiScale => _currentUiScale;
    internal bool IsSettingsOpen { get; private set; }

    internal event Action<bool>? OpenStateChanged;

    public SettingsWindow(MainWindow ownerWindow)
    {
        _ownerWindow = ownerWindow ?? throw new ArgumentNullException(nameof(ownerWindow));
        InitializeComponent();
        SyncThemeResources(ownerWindow.Resources);

        PreviewKeyDown += SettingsWindow_PreviewKeyDown;
        PreviewMouseLeftButtonDown += (s, e) =>
        {
            if (!IsActive)
            {
                Activate();
            }
        };
    }

    public void InitializeComponent()
    {
        if (_contentLoaded) return;
        _contentLoaded = true;

        Window root = LoadWindowRoot();

        Title = root.Title;
        Width = root.Width;
        if (!double.IsNaN(root.Height)) Height = root.Height;
        SizeToContent = root.SizeToContent;
        WindowStyle = root.WindowStyle;
        AllowsTransparency = root.AllowsTransparency;
        Background = root.Background;
        ResizeMode = root.ResizeMode;
        ShowInTaskbar = root.ShowInTaskbar;
        WindowStartupLocation = root.WindowStartupLocation;
        FontFamily = root.FontFamily;
        FontWeight = root.FontWeight;
        SnapsToDevicePixels = root.SnapsToDevicePixels;
        UseLayoutRounding = root.UseLayoutRounding;
        TextOptions.SetTextFormattingMode(this, TextOptions.GetTextFormattingMode(root));
        TextOptions.SetTextRenderingMode(this, TextOptions.GetTextRenderingMode(root));
        TextOptions.SetTextHintingMode(this, TextOptions.GetTextHintingMode(root));
        RenderOptions.SetEdgeMode(this, RenderOptions.GetEdgeMode(root));
        RenderOptions.SetBitmapScalingMode(this, RenderOptions.GetBitmapScalingMode(root));

        settingsScaleHost = root.FindName("settingsScaleHost") as Grid;
        settingsLayoutScaleTransform = root.FindName("settingsLayoutScaleTransform") as ScaleTransform;
        settingsRootBorder = root.FindName("settingsRootBorder") as Border;
        settingsThemeOverlay = root.FindName("settingsThemeOverlay") as System.Windows.Shapes.Rectangle;
        settingsScrollViewer = (ScrollViewer)root.FindName("settingsScrollViewer");
        borderSettingsTitleBar = root.FindName("borderSettingsTitleBar") as Border;
        btnSettingsClose = root.FindName("btnSettingsClose") as System.Windows.Controls.Button;

        cbEnableOsd = (System.Windows.Controls.CheckBox)root.FindName("cbEnableOsd");
        panelOsdDuration = root.FindName("panelOsdDuration") as Grid;
        sliderOsdDuration = (Slider)root.FindName("sliderOsdDuration");
        borderOsdDurationKeycap = root.FindName("borderOsdDurationKeycap") as Border;
        txtOsdDuration = (System.Windows.Controls.TextBox)root.FindName("txtOsdDuration");
        gridOsdPosition = root.FindName("gridOsdPosition") as Grid;
        borderOsdPosPill = root.FindName("borderOsdPosPill") as Border;
        osdPosPillTranslate = root.FindName("osdPosPillTranslate") as TranslateTransform;
        if (gridOsdPosition != null)
        {
            gridOsdPosition.SizeChanged += (_, _) => UpdateOsdPositionPill(_selectedOsdPosIndex, animate: false);
        }
        btnOsdPosCenter = root.FindName("btnOsdPosCenter") as System.Windows.Controls.Button;
        btnOsdPosBottom = root.FindName("btnOsdPosBottom") as System.Windows.Controls.Button;
        btnOsdPosTop = root.FindName("btnOsdPosTop") as System.Windows.Controls.Button;

        cbSoundFeedback = (System.Windows.Controls.CheckBox)root.FindName("cbSoundFeedback");
        panelSoundVolume = root.FindName("panelSoundVolume") as Grid;
        sliderSoundVolume = (Slider)root.FindName("sliderSoundVolume");
        borderSoundVolumeKeycap = root.FindName("borderSoundVolumeKeycap") as Border;
        txtSoundVolume = (System.Windows.Controls.TextBox)root.FindName("txtSoundVolume");

        cbStartup = (System.Windows.Controls.CheckBox)root.FindName("cbStartup");
        cbStartMinimized = (System.Windows.Controls.CheckBox)root.FindName("cbStartMinimized");
        cbRunAsAdmin = (System.Windows.Controls.CheckBox)root.FindName("cbRunAsAdmin");

        btnOpenFolder = (System.Windows.Controls.Button)root.FindName("btnOpenFolder");
        btnChangeFolder = (System.Windows.Controls.Button)root.FindName("btnChangeFolder");
        btnResetData = (System.Windows.Controls.Button)root.FindName("btnResetData");
        tbStoragePath = (TextBlock)root.FindName("tbStoragePath");

        borderSettingsModalOverlay = root.FindName("borderSettingsModalOverlay") as Border;
        borderSettingsModalCard = root.FindName("borderSettingsModalCard") as Border;
        settingsModalCardMove = root.FindName("settingsModalCardMove") as TranslateTransform;
        tbSettingsModalTitle = root.FindName("tbSettingsModalTitle") as TextBlock;
        tbSettingsModalMessage = root.FindName("tbSettingsModalMessage") as TextBlock;
        btnSettingsModalCancel = root.FindName("btnSettingsModalCancel") as System.Windows.Controls.Button;
        btnSettingsModalConfirm = root.FindName("btnSettingsModalConfirm") as System.Windows.Controls.Button;

        if (borderSettingsTitleBar != null)
        {
            borderSettingsTitleBar.MouseLeftButtonDown += TitleBar_MouseLeftButtonDown;
        }
        if (btnSettingsClose != null)
        {
            btnSettingsClose.Click += (_, _) => HideSettings(immediate: false);
        }
        if (sliderOsdDuration != null)
        {
            sliderOsdDuration.PreviewMouseWheel += ForwardSliderWheelToScrollViewer;
        }
        if (sliderSoundVolume != null)
        {
            sliderSoundVolume.PreviewMouseWheel += ForwardSliderWheelToScrollViewer;
        }
        if (btnSettingsModalCancel != null)
        {
            btnSettingsModalCancel.Click += (_, _) => CloseConfirmationModal();
        }
        if (btnSettingsModalConfirm != null)
        {
            btnSettingsModalConfirm.Click += (_, _) =>
            {
                Action? action = _pendingModalConfirmAction;
                CloseConfirmationModal(immediate: true);
                action?.Invoke();
            };
        }
        if (borderSettingsModalOverlay != null)
        {
            borderSettingsModalOverlay.MouseLeftButtonDown += (_, e) =>
            {
                if (ReferenceEquals(e.OriginalSource, borderSettingsModalOverlay))
                {
                    CloseConfirmationModal();
                    e.Handled = true;
                }
            };
        }

        if (double.IsFinite(Width) && Width > 0)
        {
            _preferredWidth = Width;
        }

        object content = root.Content;
        root.Content = null;
        root.Resources = new ResourceDictionary();
        Content = content;
        if (settingsRootBorder != null) _fade = new WindowFade(this, settingsRootBorder, settingsScrollViewer);
        try { root.Close(); } catch { }
    }

    private void ForwardSliderWheelToScrollViewer(object sender, MouseWheelEventArgs e)
    {
        if (sender is Slider slider && !slider.IsFocused && settingsScrollViewer != null)
        {
            e.Handled = true;
            var eventArg = new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta)
            {
                RoutedEvent = UIElement.MouseWheelEvent,
                Source = sender
            };
            settingsScrollViewer.RaiseEvent(eventArg);
        }
    }

    // Only the copy built into the exe is ever loaded, never a file next to it.
    private static Window LoadWindowRoot()
    {
        using Stream stream = typeof(SettingsWindow).Assembly.GetManifestResourceStream("MicMute.SettingsWindow.xaml")
            ?? throw new FileNotFoundException("Embedded SettingsWindow.xaml was not found.");
        using StreamReader reader = new(stream);
        Window root = (Window)XamlReader.Parse(System.Text.RegularExpressions.Regex.Replace(reader.ReadToEnd(), @"\s+x:Class=""[^""]+""", ""));
        bool valid = root.FindName("cbEnableOsd") is System.Windows.Controls.CheckBox
            && root.FindName("sliderOsdDuration") is Slider
            && root.FindName("txtOsdDuration") is System.Windows.Controls.TextBox
            && root.FindName("cbSoundFeedback") is System.Windows.Controls.CheckBox
            && root.FindName("sliderSoundVolume") is Slider
            && root.FindName("txtSoundVolume") is System.Windows.Controls.TextBox
            && root.FindName("cbStartup") is System.Windows.Controls.CheckBox
            && root.FindName("cbStartMinimized") is System.Windows.Controls.CheckBox
            && root.FindName("cbRunAsAdmin") is System.Windows.Controls.CheckBox
            && root.FindName("btnOpenFolder") is System.Windows.Controls.Button
            && root.FindName("btnChangeFolder") is System.Windows.Controls.Button
            && root.FindName("btnResetData") is System.Windows.Controls.Button
            && root.FindName("tbStoragePath") is TextBlock
            && root.FindName("settingsScrollViewer") is ScrollViewer;
        if (valid) return root;
        root.Close();
        throw new InvalidDataException("SettingsWindow.xaml is missing required controls.");
    }

    internal void WarmUpHandle()
    {
        if (_allowForceClose) return;
        try
        {
            new WindowInteropHelper(this).EnsureHandle();
        }
        catch
        {
        }
    }

    internal void SyncThemeResources(ResourceDictionary sharedResources)
    {
        if (sharedResources != null)
        {
            Resources = sharedResources;
        }
    }

    internal void CaptureThemeSnapshotIfVisible()
    {
        if (!IsLoaded || !IsVisible || ActualWidth <= 0 || settingsRootBorder == null || settingsThemeOverlay == null)
        {
            return;
        }
        try
        {
            DpiScale dpi = VisualTreeHelper.GetDpi(this);
            int pixelW = Math.Max(1, (int)Math.Ceiling(settingsRootBorder.ActualWidth * dpi.DpiScaleX));
            int pixelH = Math.Max(1, (int)Math.Ceiling(settingsRootBorder.ActualHeight * dpi.DpiScaleY));
            var rtb = new System.Windows.Media.Imaging.RenderTargetBitmap(pixelW, pixelH, dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
            rtb.Render(settingsRootBorder);
            rtb.Freeze();
            var imgBrush = new ImageBrush(rtb);
            imgBrush.Freeze();
            UiMotion.Stop(settingsThemeOverlay, UIElement.OpacityProperty, 1.0);
            settingsThemeOverlay.Fill = imgBrush;
            settingsThemeOverlay.Visibility = Visibility.Visible;
        }
        catch { }
    }

    internal void PrepareThemeCrossfadeIfVisible()
    {
        if (!IsLoaded || !IsVisible || settingsThemeOverlay == null || settingsThemeOverlay.Visibility != Visibility.Visible)
        {
            return;
        }
        UpdateLayout();
    }

    internal void PlayThemeCrossfadeIfVisible()
    {
        if (!IsLoaded || !IsVisible || settingsThemeOverlay == null || settingsThemeOverlay.Visibility != Visibility.Visible)
        {
            return;
        }
        UiMotion.To(settingsThemeOverlay, UIElement.OpacityProperty, 0.0, UiMotion.Slow, from: 1.0, finished: ClearThemeOverlay);
    }

    private void ClearThemeOverlay()
    {
        if (settingsThemeOverlay == null) return;
        UiMotion.Stop(settingsThemeOverlay, UIElement.OpacityProperty, 0.0);
        settingsThemeOverlay.Visibility = Visibility.Collapsed;
        settingsThemeOverlay.Fill = null;
    }

    internal void UpdateOsdPositionPill(int index, bool animate)
    {
        _selectedOsdPosIndex = Math.Clamp(index, 0, 2);
        if (gridOsdPosition == null || borderOsdPosPill == null || osdPosPillTranslate == null) return;

        double totalW = gridOsdPosition.ActualWidth;
        if (!double.IsFinite(totalW) || totalW <= 4.0) return;

        // 3 equal * columns separated by two 2px gap columns
        const double gap = 2.0;
        double segmentW = Math.Max(1.0, (totalW - (gap * 2.0)) / 3.0);
        borderOsdPosPill.Width = segmentW;
        double targetX = _selectedOsdPosIndex * (segmentW + gap);

        UiMotion.To(osdPosPillTranslate, TranslateTransform.XProperty, targetX, UiMotion.Normal, animate && IsLoaded && IsVisible);
    }

    private double MeasureUnscaledContentHeight()
    {
        if (settingsRootBorder != null)
        {
            settingsRootBorder.Measure(new System.Windows.Size(_preferredWidth, double.PositiveInfinity));
            if (double.IsFinite(settingsRootBorder.DesiredSize.Height) && settingsRootBorder.DesiredSize.Height > 0)
            {
                return settingsRootBorder.DesiredSize.Height;
            }
        }
        return 560.0;
    }

    private bool ApplyUiScale(double scale)
    {
        double clampedScale = Math.Clamp(scale, UiBehavior.MinimumUiScale, 1.0);
        bool changed = Math.Abs(_currentUiScale - clampedScale) > 0.0005;
        _currentUiScale = clampedScale;
        if (settingsLayoutScaleTransform != null)
        {
            if (Math.Abs(settingsLayoutScaleTransform.ScaleX - clampedScale) > 0.0005)
                settingsLayoutScaleTransform.ScaleX = clampedScale;
            if (Math.Abs(settingsLayoutScaleTransform.ScaleY - clampedScale) > 0.0005)
                settingsLayoutScaleTransform.ScaleY = clampedScale;
        }
        if (changed)
        {
            settingsScaleHost?.InvalidateMeasure();
            InvalidateMeasure();
        }
        return changed;
    }

    internal void ApplyAdaptiveBounds(DipRect workArea, DipRect? anchorBounds)
    {
        double maxAllowedHeight = UiBehavior.CalculateAdaptiveMaxHeight(workArea.Height, UiBehavior.DefaultAdaptiveVerticalMargin);
        if (Math.Abs(MaxHeight - maxAllowedHeight) > 0.5) MaxHeight = maxAllowedHeight;

        double naturalHeight = MeasureUnscaledContentHeight();
        double scale = UiBehavior.CalculateAdaptiveScale(
            workArea,
            _preferredWidth,
            naturalHeight,
            UiBehavior.DefaultAdaptiveVerticalMargin,
            UiBehavior.DefaultAdaptiveHorizontalMargin,
            UiBehavior.MinimumUiScale);
        ApplyUiScale(scale);

        double scaledWidth = Math.Min(workArea.Width, Math.Ceiling(_preferredWidth * scale));
        double scaledHeight = Math.Min(maxAllowedHeight, Math.Ceiling(naturalHeight * scale));

        DipRect placed = anchorBounds.HasValue
            ? UiBehavior.CalculateAdjacentPopupBounds(
                workArea,
                anchorBounds.Value,
                scaledWidth,
                scaledHeight,
                gap: 12.0,
                verticalMargin: UiBehavior.DefaultAdaptiveVerticalMargin)
            : UiBehavior.ClampWindowBoundsToWorkArea(
                workArea,
                new DipRect(Left, Top, scaledWidth, scaledHeight),
                UiBehavior.DefaultAdaptiveVerticalMargin);

        Width = placed.Width;
        Left = placed.Left;
        Top = placed.Top;

        if (anchorBounds.HasValue)
        {
            double anchorCenter = anchorBounds.Value.Left + (anchorBounds.Value.Width / 2.0);
            double popupCenter = placed.Left + (placed.Width / 2.0);
            _openedSideDirection = popupCenter >= anchorCenter ? 1 : -1;
        }
    }

    internal void ShowSettings(DipRect workArea, DipRect anchorBounds)
    {
        SyncThemeResources(_ownerWindow.Resources);

        if (Owner == null && _ownerWindow.IsVisible)
        {
            try { Owner = _ownerWindow; } catch { }
        }

        ApplyAdaptiveBounds(workArea, anchorBounds);

        bool wasOpen = IsSettingsOpen;
        bool appearing = !IsVisible;
        IsSettingsOpen = true;
        if (appearing)
        {
            _fade?.Prepare();
            WindowFade.Present(this);
        }
        Activate();
        UpdateOsdPositionPill(_selectedOsdPosIndex, animate: false);
        if (wasOpen) return;

        // While the window is still fading out this only turns the fade around.
        _fade?.Show(appearing, new Vector(-ContentOffset * _openedSideDirection, 0));
        OpenStateChanged?.Invoke(true);
    }

    internal void HideSettings(bool immediate = false)
    {
        CloseConfirmationModal(immediate: true);

        bool wasOpen = IsSettingsOpen;
        IsSettingsOpen = false;
        if (wasOpen) OpenStateChanged?.Invoke(false);
        if (!IsVisible) return;

        if (immediate || _fade == null) FinishHiding();
        else if (wasOpen) _fade.Hide(FinishHiding);
    }

    private void FinishHiding()
    {
        ClearThemeOverlay();
        Hide();
        _fade?.Reset();
    }

    internal void ForceClose()
    {
        _allowForceClose = true;
        IsSettingsOpen = false;
        CloseConfirmationModal(immediate: true);
        ClearThemeOverlay();
        _fade?.Reset();
        OpenStateChanged = null;
        try { Close(); } catch { }
    }

    internal void ShowConfirmationModal(string title, string message, string confirmLabel, Action onConfirm, bool isDanger = false)
    {
        if (borderSettingsModalOverlay == null || tbSettingsModalTitle == null || tbSettingsModalMessage == null || btnSettingsModalConfirm == null)
        {
            onConfirm();
            return;
        }

        _pendingModalConfirmAction = onConfirm;
        tbSettingsModalTitle.Text = title;
        tbSettingsModalMessage.Text = message;
        btnSettingsModalConfirm.Content = confirmLabel;
        btnSettingsModalConfirm.Style = (Style)FindResource(isDanger ? "DangerActionButtonStyle" : "SecondaryActionButtonStyle");

        if (btnSettingsModalCancel != null)
        {
            btnSettingsModalCancel.Visibility = Visibility.Visible;
        }
        Grid.SetColumn(btnSettingsModalConfirm, 2);
        Grid.SetColumnSpan(btnSettingsModalConfirm, 1);

        if (settingsScrollViewer != null)
        {
            settingsScrollViewer.IsEnabled = false;
        }
        UiModal.Show(borderSettingsModalOverlay, settingsModalCardMove, animate: IsLoaded && IsVisible);
        btnSettingsModalCancel?.Focus();
    }

    internal void CloseConfirmationModal(bool immediate = false)
    {
        _pendingModalConfirmAction = null;
        if (settingsScrollViewer != null)
        {
            settingsScrollViewer.IsEnabled = true;
        }
        UiModal.Hide(borderSettingsModalOverlay, animate: !immediate && IsLoaded && IsVisible);
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject dep && FindVisualParent<ButtonBase>(dep) != null)
        {
            return;
        }
        if (e.LeftButton == MouseButtonState.Pressed)
        {
            ReleaseCapture();
            SendMessage(new WindowInteropHelper(this).Handle, WM_NCLBUTTONDOWN, (IntPtr)HTCAPTION, IntPtr.Zero);
        }
    }

    private void SettingsWindow_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (borderSettingsModalOverlay != null && borderSettingsModalOverlay.Visibility == Visibility.Visible)
        {
            if (e.Key == Key.Escape)
            {
                CloseConfirmationModal();
                e.Handled = true;
                return;
            }
            if (e.Key == Key.Tab && btnSettingsModalCancel != null && btnSettingsModalConfirm != null)
            {
                if (btnSettingsModalCancel.IsKeyboardFocusWithin)
                    btnSettingsModalConfirm.Focus();
                else
                    btnSettingsModalCancel.Focus();
                e.Handled = true;
                return;
            }
            return;
        }

        if (e.Key == Key.Escape)
        {
            // Let focused duration/volume textboxes handle Escape revert first if focused;
            // otherwise close the Settings window cleanly.
            if (Keyboard.FocusedElement is System.Windows.Controls.TextBox)
            {
                return;
            }
            HideSettings(immediate: false);
            e.Handled = true;
        }
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        if (IsVisible)
        {
            DipRect? workArea = _ownerWindow.GetWorkAreaForWindow(this);
            if (workArea.HasValue)
            {
                ApplyAdaptiveBounds(workArea.Value, anchorBounds: null);
            }
        }
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (!_allowForceClose)
        {
            e.Cancel = true;
            HideSettings(immediate: false);
            return;
        }
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        IsSettingsOpen = false;
        CloseConfirmationModal(immediate: true);
        ClearThemeOverlay();
        _fade?.Reset();
        OpenStateChanged = null;
        try { Owner = null; } catch { }
        Resources = new ResourceDictionary();
        base.OnClosed(e);
    }

    private static T? FindVisualParent<T>(DependencyObject? child) where T : DependencyObject
    {
        DependencyObject? current = child;
        while (current != null)
        {
            if (current is T match) return match;
            current = current is Visual || current is System.Windows.Media.Media3D.Visual3D
                ? VisualTreeHelper.GetParent(current)
                : LogicalTreeHelper.GetParent(current);
        }
        return null;
    }
}
