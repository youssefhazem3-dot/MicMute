using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace MicMute;

/// <summary>
/// The app's motion language. Every animation goes through here, so all of them share three timings, continue
/// from wherever the element currently is, respect the Windows "Animation effects" setting and leave no
/// clock running when they are done.
/// </summary>
internal static class UiMotion
{
    /// <summary>Direct feedback under the pointer, and anything that is leaving.</summary>
    internal static readonly Duration Quick = new(TimeSpan.FromMilliseconds(120));
    /// <summary>State changes and things that appear.</summary>
    internal static readonly Duration Normal = new(TimeSpan.FromMilliseconds(180));
    /// <summary>Changes that cover a whole window.</summary>
    internal static readonly Duration Slow = new(TimeSpan.FromMilliseconds(260));

    /// <summary>Starts fast and settles without overshooting. For everything that arrives or changes.</summary>
    internal static readonly IEasingFunction Decelerate = CreateFrozen(new ExponentialEase { Exponent = 3.2, EasingMode = EasingMode.EaseOut });

    /// <summary>For everything that leaves.</summary>
    internal static readonly IEasingFunction Accelerate = CreateFrozen(new CubicEase { EasingMode = EasingMode.EaseIn });

    private const int MaximumFrameRate = 120;

    /// <summary>Lets tests simulate the Windows setting; null follows Windows.</summary>
    internal static bool? EnabledForTesting { get; set; }

    /// <summary>Settings > Accessibility > Visual effects > Animation effects. Read live, so no restart is needed.</summary>
    internal static bool Enabled => EnabledForTesting ?? SystemParameters.ClientAreaAnimation;

    /// <summary>
    /// The highest rate up to 120 fps that shows every frame for the same number of screen refreshes. A 180 Hz
    /// screen gets 90 fps, for example: half the work, and still perfectly even.
    /// </summary>
    internal static int ChooseFrameRate(int refreshRate)
    {
        if (refreshRate < 50) return 60; // unknown, or a virtual display
        int refreshesPerFrame = (refreshRate + MaximumFrameRate - 1) / MaximumFrameRate;
        return (int)Math.Round(refreshRate / (double)refreshesPerFrame);
    }

    // The newest animation per property. An interrupted animation still reports completion later; it must not
    // run its follow-up then.
    private static readonly ConditionalWeakTable<DependencyObject, Dictionary<DependencyProperty, object>> Newest = new();

    /// <summary>
    /// Moves a property to <paramref name="value"/>, starting from where it is now unless <paramref name="from"/>
    /// is given. The property holds its final value from the start, so an interruption can never leave it half way.
    /// </summary>
    /// <param name="animate">False jumps to the value, for example while the window is hidden.</param>
    /// <param name="finished">Runs once the value is reached, unless another animation took over.</param>
    internal static void To(DependencyObject? target, DependencyProperty property, double value, Duration duration,
        bool animate = true, double? from = null, bool leaving = false, Action? finished = null)
    {
        if (target == null)
        {
            finished?.Invoke();
            return;
        }
        double start = from ?? (double)target.GetValue(property);
        AnimationTimeline? animation = animate && Enabled && Math.Abs(start - value) > 0.0001
            ? new DoubleAnimation(start, value, duration) { EasingFunction = leaving ? Accelerate : Decelerate, FillBehavior = FillBehavior.Stop }
            : null;
        Run(target, property, value, animation, finished);
    }

    /// <summary>Fades an unfrozen brush to another color.</summary>
    internal static void To(SolidColorBrush brush, Color value, Duration duration, bool animate = true)
    {
        Color start = brush.Color;
        Run(brush, SolidColorBrush.ColorProperty, value, animate && Enabled && start != value
            ? new ColorAnimation(start, value, duration) { EasingFunction = Decelerate, FillBehavior = FillBehavior.Stop }
            : null, null);
    }

    /// <summary>Moves a property briefly to <paramref name="peak"/> and back to its resting value.</summary>
    internal static void Pulse(DependencyObject target, DependencyProperty property, double peak, double rest, Duration duration, bool animate = true)
    {
        AnimationTimeline? animation = null;
        if (animate && Enabled)
        {
            var frames = new DoubleAnimationUsingKeyFrames { Duration = duration, FillBehavior = FillBehavior.Stop };
            frames.KeyFrames.Add(new EasingDoubleKeyFrame(peak, KeyTime.FromPercent(0.4), Decelerate));
            frames.KeyFrames.Add(new EasingDoubleKeyFrame(rest, KeyTime.FromPercent(1.0), Decelerate));
            animation = frames;
        }
        Run(target, property, rest, animation, null);
    }

    /// <summary>Repeats until <see cref="Stop"/>; only for work in progress. Stands still when animations are off.</summary>
    internal static void Loop(DependencyObject? target, DependencyProperty property, AnimationTimeline animation)
    {
        if (target == null || !Enabled) return;
        animation.RepeatBehavior = RepeatBehavior.Forever;
        ((IAnimatable)target).BeginAnimation(property, animation);
    }

    /// <summary>Ends any animation of the property and puts it at rest.</summary>
    internal static void Stop(DependencyObject? target, DependencyProperty property, object rest)
    {
        if (target != null) Run(target, property, rest, null, null);
    }

    private static void Run(DependencyObject target, DependencyProperty property, object value, AnimationTimeline? animation, Action? finished)
    {
        object token = new();
        Dictionary<DependencyProperty, object> newest = Newest.GetOrCreateValue(target);
        newest[property] = token;
        target.SetValue(property, value);
        if (animation == null)
        {
            ((IAnimatable)target).BeginAnimation(property, null);
            finished?.Invoke();
            return;
        }
        animation.Completed += (_, _) =>
        {
            if (!ReferenceEquals(newest[property], token)) return;
            ((IAnimatable)target).BeginAnimation(property, null); // release the clock; the value is already in place
            finished?.Invoke();
        };
        ((IAnimatable)target).BeginAnimation(property, animation, HandoffBehavior.SnapshotAndReplace);
    }

    private static T CreateFrozen<T>(T freezable) where T : Freezable
    {
        freezable.Freeze();
        return freezable;
    }

    /// <summary>
    /// Keeps a ready-made picture of an element, so fading or moving it does not redraw its contents.
    /// ClearType stays off because it cannot be blended onto a transparent window.
    /// </summary>
    internal static void EnableCache(UIElement? element, Visual? dpiReference = null)
    {
        if (element == null) return;
        DpiScale dpi = VisualTreeHelper.GetDpi(dpiReference ?? element);
        double scale = Math.Clamp(Math.Max(dpi.DpiScaleX, dpi.DpiScaleY), 1.0, 2.5);
        if (element.CacheMode is BitmapCache existing && !existing.EnableClearType && Math.Abs(existing.RenderAtScale - scale) < 0.05) return;
        element.CacheMode = new BitmapCache(scale) { EnableClearType = false, SnapsToDevicePixels = false };
    }

    internal static void ClearCache(UIElement? element)
    {
        if (element?.CacheMode != null) element.CacheMode = null;
    }
}
