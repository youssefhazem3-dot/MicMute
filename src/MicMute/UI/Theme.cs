using System.Collections.Generic;
using System.Windows.Media;

namespace MicMute;

/// <summary>
/// The app's colors. The dark and the light theme fill the same roles with the same steps in brightness, so they
/// look alike and read equally well. The windows, the mute popup and the tray menu all take their colors from here.
/// </summary>
/// <remarks>
/// Fills tell things apart: buttons are raised (<see cref="Button"/>), fields are sunken (<see cref="Field"/>).
/// Only windows, cards and menus have an outline. Red means muted or destructive and nothing else.
/// </remarks>
internal sealed class Theme
{
    internal static readonly Theme Dark = new()
    {
        Window = Rgb(0x161618), Frame = Rgb(0x2B2B2E), Card = Rgb(0x1F1F22), Field = Rgb(0x141416),
        Button = Rgb(0x2E2E33), ButtonHover = Rgb(0x3A3A40), Line = Argb(0x17FFFFFF),
        Hover = Argb(0x18FFFFFF), Pressed = Argb(0x30FFFFFF), Scrim = Argb(0xB8000000),
        Text = Rgb(0xF4F4F5), SoftText = Rgb(0xB0B0BA), Accent = Rgb(0xF4F4F5), OnAccent = Rgb(0x18181B),
        SwitchOff = Rgb(0x4B4B53), SwitchKnob = Rgb(0xF4F4F5),
        Red = Rgb(0xE5484D), RedPressed = Rgb(0xC93A3F), RedText = Rgb(0xFF8B8B),
        RedSoft = Argb(0x2BE5484D), RedSoftHover = Argb(0x47E5484D)
    };

    internal static readonly Theme Light = new()
    {
        Window = Rgb(0xF1F1F3), Frame = Rgb(0xDEDEE1), Card = Rgb(0xFFFFFF), Field = Rgb(0xF1F1F3),
        Button = Rgb(0xE6E6EA), ButtonHover = Rgb(0xDADADF), Line = Argb(0x14000000),
        Hover = Argb(0x12000000), Pressed = Argb(0x23000000), Scrim = Argb(0x73000000),
        Text = Rgb(0x1C1C1F), SoftText = Rgb(0x5B5B65), Accent = Rgb(0x1F1F23), OnAccent = Rgb(0xFFFFFF),
        SwitchOff = Rgb(0xC6C6CD), SwitchKnob = Rgb(0xFFFFFF),
        Red = Rgb(0xE5484D), RedPressed = Rgb(0xC93A3F), RedText = Rgb(0xB8232A),
        RedSoft = Argb(0x1FE5484D), RedSoftHover = Argb(0x33E5484D)
    };

    internal static Theme Of(bool light) => light ? Light : Dark;

    public required Color Window { get; init; }
    /// <summary>The line around a window. Solid, because nothing of ours lies behind it.</summary>
    public required Color Frame { get; init; }
    public required Color Card { get; init; }
    public required Color Field { get; init; }
    public required Color Button { get; init; }
    public required Color ButtonHover { get; init; }
    public required Color Line { get; init; }
    /// <summary>Laid over any background, for things without a fill of their own.</summary>
    public required Color Hover { get; init; }
    public required Color Pressed { get; init; }
    public required Color Scrim { get; init; }
    public required Color Text { get; init; }
    public required Color SoftText { get; init; }
    /// <summary>Whatever is on, selected or live.</summary>
    public required Color Accent { get; init; }
    public required Color OnAccent { get; init; }
    public required Color SwitchOff { get; init; }
    public required Color SwitchKnob { get; init; }
    public required Color Red { get; init; }
    public required Color RedPressed { get; init; }
    public required Color RedText { get; init; }
    public required Color RedSoft { get; init; }
    public required Color RedSoftHover { get; init; }

    private Dictionary<string, SolidColorBrush>? _brushes;

    /// <summary>The colors under the names the XAML files use. Frozen, so all windows can share them.</summary>
    public IReadOnlyDictionary<string, SolidColorBrush> Brushes => _brushes ??= new()
    {
        ["WindowBrush"] = Brush(Window),
        ["FrameBrush"] = Brush(Frame),
        ["CardBrush"] = Brush(Card),
        ["FieldBrush"] = Brush(Field),
        ["ButtonBrush"] = Brush(Button),
        ["ButtonHoverBrush"] = Brush(ButtonHover),
        ["LineBrush"] = Brush(Line),
        ["HoverBrush"] = Brush(Hover),
        ["PressedBrush"] = Brush(Pressed),
        ["ScrimBrush"] = Brush(Scrim),
        ["TextBrush"] = Brush(Text),
        ["SoftTextBrush"] = Brush(SoftText),
        ["AccentBrush"] = Brush(Accent),
        ["OnAccentBrush"] = Brush(OnAccent),
        ["SwitchOffBrush"] = Brush(SwitchOff),
        ["SwitchKnobBrush"] = Brush(SwitchKnob),
        ["RedBrush"] = Brush(Red),
        ["RedPressedBrush"] = Brush(RedPressed),
        ["RedTextBrush"] = Brush(RedText),
        ["RedSoftBrush"] = Brush(RedSoft),
        ["RedSoftHoverBrush"] = Brush(RedSoftHover)
    };

    /// <summary>The same color for the tray menu, which is drawn by Windows Forms.</summary>
    internal static System.Drawing.Color ForTray(Color color) => System.Drawing.Color.FromArgb(color.A, color.R, color.G, color.B);

    private static SolidColorBrush Brush(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private static Color Rgb(uint rgb) => Argb(0xFF000000 | rgb);

    private static Color Argb(uint argb) => Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb);
}
