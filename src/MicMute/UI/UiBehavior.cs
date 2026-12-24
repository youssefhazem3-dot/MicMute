using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using System.Windows.Input;
using System.Windows.Threading;

namespace MicMute;

public readonly record struct PixelSize(int Width, int Height);

public readonly record struct PixelRect(int Left, int Top, int Width, int Height);

public readonly record struct DipRect(double Left, double Top, double Width, double Height);

public static class UiBehavior
{
    public const double MinimumOsdDuration = 0.1;
    public const double MaximumOsdDuration = 30.0;
    public const int NotifyIconTooltipMaximumLength = 127;
    public const double DefaultAdaptiveVerticalMargin = 24.0;
    public const double DefaultAdaptiveHorizontalMargin = 24.0;
    public const double MinimumWindowHeight = 260.0;
    public const double MinimumUiScale = 0.55;
    public const double DynamicContentHeightHeadroom = 52.0;

    private static string StripDurationSuffix(string text)
    {
        string candidate = text.Trim();
        if (candidate.EndsWith("seconds", StringComparison.OrdinalIgnoreCase))
        {
            return candidate.Substring(0, candidate.Length - 7).Trim();
        }
        if (candidate.EndsWith("sec", StringComparison.OrdinalIgnoreCase))
        {
            return candidate.Substring(0, candidate.Length - 3).Trim();
        }
        if (candidate.EndsWith("s", StringComparison.OrdinalIgnoreCase))
        {
            return candidate.Substring(0, candidate.Length - 1).Trim();
        }
        return candidate;
    }

    public static bool TryParseOsdDuration(string? text, CultureInfo culture, out double duration)
    {
        duration = 0;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        const NumberStyles styles = NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent | NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite;
        string candidate = StripDurationSuffix(text);
        string normalized = candidate.Replace(',', '.');
        if (!double.TryParse(candidate, styles, culture, out duration)
            && !double.TryParse(normalized, styles, CultureInfo.InvariantCulture, out duration)
            && !double.TryParse(candidate, styles, CultureInfo.InvariantCulture, out duration))
        {
            return false;
        }

        return double.IsFinite(duration) && duration >= MinimumOsdDuration && duration <= MaximumOsdDuration;
    }

    public static bool TryParseAnyNumber(string? text, out double value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(text)) return false;
        string candidate = StripDurationSuffix(text);

        const NumberStyles styles = NumberStyles.Float;
        string normalized = candidate.Replace(',', '.');
        if (double.TryParse(candidate, styles, CultureInfo.CurrentCulture, out value) ||
            double.TryParse(normalized, styles, CultureInfo.InvariantCulture, out value) ||
            double.TryParse(candidate, styles, CultureInfo.InvariantCulture, out value))
        {
            return double.IsFinite(value);
        }
        return false;
    }

    public static string FormatOsdDuration(double duration, CultureInfo culture)
    {
        double safeDuration = double.IsFinite(duration)
            ? Math.Clamp(duration, MinimumOsdDuration, MaximumOsdDuration)
            : MinimumOsdDuration;
        return safeDuration.ToString("F1", culture);
    }

    public const int MinimumSoundVolume = 0;
    public const int MaximumSoundVolume = 100;
    public const int DefaultSoundVolume = 100;

    public static bool TryParseSoundVolume(string? text, out int volume)
    {
        volume = 0;
        if (string.IsNullOrWhiteSpace(text)) return false;
        string candidate = text.Trim().TrimEnd('%').Trim();
        if (!int.TryParse(candidate, NumberStyles.Integer, CultureInfo.InvariantCulture, out volume) &&
            !int.TryParse(candidate, NumberStyles.Integer, CultureInfo.CurrentCulture, out volume))
        {
            return false;
        }
        return volume >= MinimumSoundVolume && volume <= MaximumSoundVolume;
    }

    public static string FormatSoundVolume(int volume)
    {
        int safeVolume = Math.Clamp(volume, MinimumSoundVolume, MaximumSoundVolume);
        return safeVolume.ToString(CultureInfo.InvariantCulture);
    }

    public static string LimitTooltip(string? tooltip)
    {
        if (string.IsNullOrEmpty(tooltip))
        {
            return string.Empty;
        }
        return tooltip.Length <= NotifyIconTooltipMaximumLength
            ? tooltip
            : tooltip.Substring(0, NotifyIconTooltipMaximumLength);
    }

    /// <summary>Computes OSD pixel bounds for Center, Top, or Bottom placement.</summary>
    public static PixelRect CalculateOsdPositionInPixels(PixelRect screenBounds, PixelSize windowSize, string? osdPosition)
    {
        int width = Math.Max(0, windowSize.Width);
        int height = Math.Max(0, windowSize.Height);
        int left = screenBounds.Left + (screenBounds.Width - width) / 2;

        string normalized = SettingsCodec.NormalizeOsdPosition(osdPosition);
        int maxTop = screenBounds.Top + Math.Max(0, screenBounds.Height - height);
        int margin = Math.Clamp(screenBounds.Height / 16, 16, 80);

        int top = normalized switch
        {
            "Top" => Math.Clamp(screenBounds.Top + margin, screenBounds.Top, maxTop),
            "Bottom" => Math.Clamp(screenBounds.Top + screenBounds.Height - height - margin, screenBounds.Top, maxTop),
            _ => screenBounds.Top + (screenBounds.Height - height) / 2
        };

        return new PixelRect(left, top, width, height);
    }

    /// <summary>
    /// Where the tray menu goes: one corner at the mouse pointer, opening upward and to the right when there is room,
    /// and never over the taskbar or outside the screen.
    /// </summary>
    public static PixelRect CalculateTrayMenuPosition(PixelRect workArea, int pointerX, int pointerY, PixelSize menu)
    {
        const int gap = 6; // to the taskbar and the edges of the screen
        int right = workArea.Left + workArea.Width, bottom = workArea.Top + workArea.Height;
        int left = pointerX + menu.Width <= right - gap ? pointerX : pointerX - menu.Width;
        int top = pointerY - menu.Height >= workArea.Top + gap ? pointerY - menu.Height : pointerY;
        left = Math.Max(workArea.Left + gap, Math.Min(left, right - gap - menu.Width));
        top = Math.Max(workArea.Top + gap, Math.Min(top, bottom - gap - menu.Height));
        return new PixelRect(left, top, menu.Width, menu.Height);
    }

    /// <summary>The key really pressed: WPF hides it behind a placeholder for Alt combinations, IMEs and dead keys.</summary>
    public static Key ResolvePressedKey(Key key, Key systemKey, Key imeProcessedKey, Key deadCharProcessedKey) => key switch
    {
        Key.System => systemKey,
        Key.ImeProcessed => imeProcessedKey,
        Key.DeadCharProcessed => deadCharProcessedKey,
        _ => key
    };

    /// <summary>The held modifiers including the Windows key, which WPF's Keyboard.Modifiers never reports.</summary>
    public static ModifierKeys WithWindowsKey(ModifierKeys modifiers, Func<Key, bool> isDown) =>
        isDown(Key.LWin) || isDown(Key.RWin) ? modifiers | ModifierKeys.Windows : modifiers;

    /// <summary>Formats a hotkey and modifiers using full or compact display labels.</summary>
    public static string FormatHotkeyText(Key key, ModifierKeys modifiers, bool compact = false)
    {
        List<string> parts = new(5);
        if (modifiers.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl");
        if (modifiers.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
        if (modifiers.HasFlag(ModifierKeys.Shift)) parts.Add("Shift");
        if (modifiers.HasFlag(ModifierKeys.Windows)) parts.Add("Win");

        if (key != Key.None)
        {
            string keyLabel = key switch
            {
                HotkeyManager.MouseMiddleKey => compact ? "M-Mid" : "Mouse Middle",
                HotkeyManager.MouseXButton1Key => compact ? "M4" : "Mouse 4",
                HotkeyManager.MouseXButton2Key => compact ? "M5" : "Mouse 5",
                _ => key.ToString()
            };
            parts.Add(keyLabel);
        }
        else if (parts.Count > 0)
        {
            parts.Add("...");
        }
        else
        {
            parts.Add("None");
        }

        return string.Join(compact ? "+" : " + ", parts);
    }

    public static double CalculateAdaptiveMaxHeight(double workAreaHeight, double verticalMargin = DefaultAdaptiveVerticalMargin, double minimumHeight = MinimumWindowHeight)
    {
        if (!double.IsFinite(workAreaHeight) || workAreaHeight <= 0)
        {
            return 750.0;
        }
        return Math.Max(minimumHeight, workAreaHeight - verticalMargin);
    }

    public static double CalculateAdaptiveScale(
        DipRect workArea,
        double designWidth,
        double designHeight,
        double verticalMargin = DefaultAdaptiveVerticalMargin,
        double horizontalMargin = DefaultAdaptiveHorizontalMargin,
        double minimumScale = MinimumUiScale)
    {
        if (!double.IsFinite(workArea.Width) || workArea.Width <= 0
            || !double.IsFinite(workArea.Height) || workArea.Height <= 0
            || !double.IsFinite(designWidth) || designWidth <= 0
            || !double.IsFinite(designHeight) || designHeight <= 0)
        {
            return 1.0;
        }

        double availableWidth = Math.Max(200.0, workArea.Width - Math.Max(0.0, horizontalMargin));
        double availableHeight = CalculateAdaptiveMaxHeight(workArea.Height, verticalMargin);

        double scaleX = availableWidth / designWidth;
        double scaleY = availableHeight / designHeight;
        double rawScale = Math.Min(1.0, Math.Min(scaleX, scaleY));

        double safeMin = double.IsFinite(minimumScale) ? Math.Clamp(minimumScale, 0.25, 1.0) : MinimumUiScale;
        return Math.Clamp(rawScale, safeMin, 1.0);
    }

    public static DipRect CalculateCenteredWindowBounds(DipRect workArea, double windowWidth, double windowHeight, double verticalMargin = DefaultAdaptiveVerticalMargin)
    {
        double width = Math.Max(200.0, Math.Min(windowWidth, workArea.Width));
        double maxHeight = CalculateAdaptiveMaxHeight(workArea.Height, verticalMargin);
        double height = Math.Min(windowHeight, maxHeight);

        double left = workArea.Left + Math.Max(0.0, (workArea.Width - width) / 2.0);
        double top = workArea.Top + Math.Max(verticalMargin / 2.0, (workArea.Height - height) / 2.0);

        if (top + height > workArea.Top + workArea.Height - (verticalMargin / 2.0))
        {
            top = Math.Max(workArea.Top + (verticalMargin / 2.0), workArea.Top + workArea.Height - height - (verticalMargin / 2.0));
        }
        if (top < workArea.Top + (verticalMargin / 2.0))
        {
            top = workArea.Top + (verticalMargin / 2.0);
        }

        return new DipRect(left, top, width, height);
    }

    public static DipRect ClampWindowBoundsToWorkArea(DipRect workArea, DipRect currentBounds, double verticalMargin = DefaultAdaptiveVerticalMargin)
    {
        double width = Math.Max(200.0, Math.Min(currentBounds.Width, workArea.Width));
        double maxHeight = CalculateAdaptiveMaxHeight(workArea.Height, verticalMargin);
        double height = Math.Min(currentBounds.Height, maxHeight);

        if (!double.IsFinite(currentBounds.Left) || !double.IsFinite(currentBounds.Top))
        {
            return CalculateCenteredWindowBounds(workArea, width, height, verticalMargin);
        }

        double halfMargin = verticalMargin / 2.0;
        double minTop = workArea.Top + halfMargin;
        double maxTop = workArea.Top + workArea.Height - height - halfMargin;
        double top = maxTop >= minTop ? Math.Clamp(currentBounds.Top, minTop, maxTop) : minTop;

        double minLeft = workArea.Left;
        double maxLeft = workArea.Left + workArea.Width - width;
        double left = maxLeft >= minLeft ? Math.Clamp(currentBounds.Left, minLeft, maxLeft) : minLeft;

        return new DipRect(left, top, width, height);
    }

    public static DipRect CalculateAdjacentPopupBounds(
        DipRect workArea,
        DipRect anchorBounds,
        double popupWidth,
        double popupHeight,
        double gap = 12.0,
        double verticalMargin = DefaultAdaptiveVerticalMargin)
    {
        double width = Math.Max(200.0, Math.Min(popupWidth, workArea.Width));
        double maxHeight = CalculateAdaptiveMaxHeight(workArea.Height, verticalMargin);
        double height = Math.Min(Math.Max(120.0, popupHeight), maxHeight);
        double safeGap = double.IsFinite(gap) ? Math.Max(0.0, gap) : 12.0;

        if (!double.IsFinite(anchorBounds.Left) || !double.IsFinite(anchorBounds.Top)
            || !double.IsFinite(anchorBounds.Width) || anchorBounds.Width <= 0)
        {
            return CalculateCenteredWindowBounds(workArea, width, height, verticalMargin);
        }

        double minLeft = workArea.Left;
        double maxLeft = workArea.Left + workArea.Width - width;
        double rightCandidate = anchorBounds.Left + anchorBounds.Width + safeGap;
        double leftCandidate = anchorBounds.Left - safeGap - width;

        double left;
        if (rightCandidate <= maxLeft + 0.5)
        {
            left = Math.Max(minLeft, rightCandidate);
        }
        else if (leftCandidate >= minLeft - 0.5)
        {
            left = Math.Min(maxLeft, leftCandidate);
        }
        else
        {
            double centered = workArea.Left + Math.Max(0.0, (workArea.Width - width) / 2.0);
            left = maxLeft >= minLeft ? Math.Clamp(centered, minLeft, maxLeft) : minLeft;
        }

        double halfMargin = verticalMargin / 2.0;
        double minTop = workArea.Top + halfMargin;
        double maxTop = workArea.Top + workArea.Height - height - halfMargin;
        double top = maxTop >= minTop ? Math.Clamp(anchorBounds.Top, minTop, maxTop) : minTop;

        return new DipRect(left, top, width, height);
    }

    public static bool ShouldStartMinimized(bool storedPreference, string[]? arguments)
    {
        if (HasArgument(arguments, "--show") || IsDiagnosticMode(arguments))
        {
            return false;
        }
        return HasArgument(arguments, "--minimized") || storedPreference;
    }


    /// <summary>
    /// The mute state to set at launch, or null to leave the microphone alone. Restarts after an update or
    /// for administrator rights keep the current state, because the user may be in a call.
    /// </summary>
    public static bool? StartupMuteRequest(int startupMuteMode, string[]? arguments)
    {
        if (HasArgument(arguments, UpdateManager.KeepMicStateFlag)) return null;
        return startupMuteMode switch { 1 => true, 2 => false, _ => null };
    }

    public static string BuildRestartArguments(int parentProcessId, bool showWindow, bool keepMicState = false)
    {
        if (parentProcessId <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(parentProcessId));
        }
        return "--wait-for-parent " + parentProcessId.ToString(CultureInfo.InvariantCulture)
            + (showWindow ? " --show" : " --minimized")
            + (keepMicState ? " " + UpdateManager.KeepMicStateFlag : string.Empty);
    }

    public static bool TryGetParentProcessId(string[]? arguments, out int processId)
    {
        processId = 0;
        if (arguments == null)
        {
            return false;
        }
        for (int index = 0; index + 1 < arguments.Length; index++)
        {
            if (string.Equals(arguments[index], "--wait-for-parent", StringComparison.OrdinalIgnoreCase)
                && int.TryParse(arguments[index + 1], NumberStyles.None, CultureInfo.InvariantCulture, out int parsed)
                && parsed > 0)
            {
                processId = parsed;
                return true;
            }
        }
        return false;
    }

    public static bool WaitForParentExit(int parentProcessId, TimeSpan timeout)
    {
        if (parentProcessId <= 0)
        {
            return true;
        }
        try
        {
            using Process parent = Process.GetProcessById(parentProcessId);
            return parent.HasExited || parent.WaitForExit((int)Math.Max(0, timeout.TotalMilliseconds));
        }
        catch (ArgumentException)
        {
            return true;
        }
        catch (InvalidOperationException)
        {
            return true;
        }
    }

    public static bool IsDiagnosticMode(string[]? arguments)
    {
        return HasArgument(arguments, "--diagnostic")
            || HasArgument(arguments, "--diag")
            || HasArgument(arguments, "-d")
            || string.Equals(Environment.GetEnvironmentVariable("MICMUTE_DIAGNOSTIC"), "1", StringComparison.OrdinalIgnoreCase);
    }

    public static bool HasArgument(string[]? arguments, string expected)
    {
        if (arguments == null)
        {
            return false;
        }
        foreach (string argument in arguments)
        {
            if (string.Equals(argument, expected, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        return false;
    }
}

public sealed class RefreshGeneration : IDisposable
{
    private long _generation;
    private int _disposed;

    public long Next()
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            return 0;
        }
        return Interlocked.Increment(ref _generation);
    }

    public bool IsCurrent(long generation)
    {
        return generation != 0
            && Volatile.Read(ref _disposed) == 0
            && Interlocked.Read(ref _generation) == generation;
    }

    public void Dispose()
    {
        Volatile.Write(ref _disposed, 1);
        Interlocked.Increment(ref _generation);
    }
}

internal sealed class DispatcherDebouncer : IDisposable
{
    private readonly object _sync = new();
    private readonly Dispatcher _dispatcher;
    private readonly RefreshGeneration _generation = new();
    private readonly DispatcherTimer _timer;
    private Action? _action;
    private long _scheduledGeneration;
    private TimeSpan _delay;
    private bool _updateQueued;

    public DispatcherDebouncer(Dispatcher dispatcher)
    {
        _dispatcher = dispatcher;
        _timer = new DispatcherTimer(DispatcherPriority.Background, dispatcher);
        _timer.Tick += OnTick;
    }

    public void Schedule(TimeSpan delay, Action action)
    {
        lock (_sync)
        {
            long generation = _generation.Next();
            if (generation == 0 || _dispatcher.HasShutdownStarted) return;
            _scheduledGeneration = generation;
            _action = action;
            _delay = delay;
            if (_updateQueued) return;
            _updateQueued = true;
            try { _dispatcher.BeginInvoke(new Action(ApplyPendingSchedule)); }
            catch (InvalidOperationException)
            {
                _updateQueued = false;
                _action = null;
            }
        }
    }

    private void ApplyPendingSchedule()
    {
        lock (_sync)
        {
            _updateQueued = false;
            if (!_generation.IsCurrent(_scheduledGeneration) || _action == null) return;
            _timer.Stop();
            _timer.Interval = _delay;
            _timer.Start();
        }
    }

    private void OnTick(object? sender, EventArgs e)
    {
        Action? action;
        lock (_sync)
        {
            _timer.Stop();
            // A newer request must receive its full delay before it runs.
            if (_updateQueued || !_generation.IsCurrent(_scheduledGeneration)) return;
            action = _action;
            _action = null;
        }
        action?.Invoke();
    }

    public void Cancel()
    {
        lock (_sync)
        {
            _generation.Next();
            _timer.Stop();
            _action = null;
        }
    }

    public void Dispose()
    {
        lock (_sync)
        {
            _generation.Dispose();
            // The owning window disposes this on its dispatcher.
            _timer.Stop();
            _timer.Tick -= OnTick;
            _action = null;
        }
    }
}
