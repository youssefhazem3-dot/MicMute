using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Media;

namespace MicMute.Tests;

internal static class ThemeCases
{
    public static void Run(Action<string, Action> test)
    {
        test("theme: every color name in the windows exists, and none is left over", NamesMatch);
        test("theme: the windows bring no colors of their own", NoOtherColors);
        test("theme: text is easy to read on every surface, equally in both themes", EquallyReadable);
        test("theme: windows, cards and controls are solid, neutral and stepped the same way", SameStructure);
    }

    /// <summary>Grey with at most a hint of another color.</summary>
    internal static bool IsNeutral(Color color) => Math.Max(color.R, Math.Max(color.G, color.B)) - Math.Min(color.R, Math.Min(color.G, color.B)) <= 10;

    private static readonly (string Name, Theme Theme)[] Both = { ("dark", Theme.Dark), ("light", Theme.Light) };

    private static string Xaml(string window)
    {
        using var reader = new StreamReader(typeof(Theme).Assembly.GetManifestResourceStream($"MicMute.{window}.xaml")!);
        return reader.ReadToEnd();
    }

    private static void NamesMatch()
    {
        string xaml = Xaml("MainWindow") + Xaml("SettingsWindow");
        var used = Regex.Matches(xaml, @"\{DynamicResource (\w+Brush)\}").Select(m => m.Groups[1].Value).ToHashSet();
        Check.True(used.Count > 10, "the windows must use the palette");
        foreach ((string name, Theme theme) in Both)
        {
            Check.Equal("", string.Join(" ", used.Except(theme.Brushes.Keys)), name + " lacks");
            Check.Equal("", string.Join(" ", theme.Brushes.Keys.Except(used)), name + " has unused");
        }
    }

    private static void NoOtherColors()
    {
        foreach (string window in new[] { "MainWindow", "SettingsWindow", "OsdWindow", "TrayMenu" })
        {
            var others = Regex.Matches(Xaml(window), "\"(#[0-9A-Fa-f]{3,8}|White|Black|Red|Gray)\"").Select(m => m.Groups[1].Value)
                .Where(color => color is not ("#FFFFFF" or "White")) // the icon on red
                .Where(color => color is not ("#000000" or "Black")); // shadows
            Check.Equal("", string.Join(" ", others), window + " must take its colors from Theme.cs:");
        }
    }

    private static void EquallyReadable()
    {
        var ratios = new Dictionary<string, List<double>>();
        foreach ((string name, Theme theme) in Both)
        {
            void Readable(string what, Color text, Color on, double least)
            {
                double ratio = Contrast(text, on);
                Check.True(ratio >= least, $"{name}: {what} has a contrast of {ratio:F1}, needs {least}");
                if (!ratios.TryGetValue(what, out var list)) ratios[what] = list = new List<double>();
                list.Add(ratio);
            }
            foreach ((string surface, Color color) in new[] { ("window", theme.Window), ("card", theme.Card), ("field", theme.Field), ("button", theme.Button) })
            {
                Readable("text on " + surface, theme.Text, color, 7);
                Readable("small text on " + surface, theme.SoftText, color, 4.5);
            }
            Readable("text on a selected item", theme.OnAccent, theme.Accent, 7);
            Readable("the muted label", theme.RedText, Over(theme.RedSoft, theme.Window), 4.5);
            Readable("a red button", theme.RedText, Over(theme.RedSoftHover, theme.Card), 4.5);
            Readable("the icon on red", Colors.White, theme.Red, 3);
            Readable("a switched-on switch", theme.Accent, theme.Card, 7);
        }
        foreach ((string what, List<double> pair) in ratios)
            Check.True(pair.Max() / pair.Min() < 1.7, $"{what}: {pair[0]:F1} in dark, but {pair[1]:F1} in light");
    }

    private static void SameStructure()
    {
        foreach ((string name, Theme theme) in Both)
        {
            foreach (Color color in new[] { theme.Window, theme.Frame, theme.Card, theme.Field, theme.Button, theme.ButtonHover, theme.Text, theme.SoftText, theme.Accent, theme.SwitchOff })
            {
                Check.Equal((byte)255, color.A, name + ": the desktop must not shine through");
                Check.True(IsNeutral(color), $"{name}: {color} must be neutral");
            }
            // How much lighter or darker a surface is than the card it lies on
            Check.True(Contrast(theme.Card, theme.Window) is > 1.05 and < 1.25, name + ": cards must stand out softly from the window");
            Check.True(Contrast(theme.Button, theme.Card) is > 1.15 and < 1.45, name + ": buttons must stand out from the card");
            Check.True(Contrast(theme.Field, theme.Card) is > 1.05 and < 1.25, name + ": fields must stand out from the card");
            Check.True(Contrast(theme.Button, theme.Field) > 1.08, name + ": a button must not look like a field");
        }
    }

    /// <summary>The contrast ratio of the accessibility guidelines (WCAG): 1 is none, 21 is black on white.</summary>
    private static double Contrast(Color a, Color b)
    {
        double x = Brightness(a), y = Brightness(b);
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    private static double Brightness(Color color)
    {
        static double Linear(byte value) => value / 255.0 is var v && v <= 0.03928 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
        return 0.2126 * Linear(color.R) + 0.7152 * Linear(color.G) + 0.0722 * Linear(color.B);
    }

    private static Color Over(Color top, Color below)
    {
        byte Mix(byte a, byte b) => (byte)Math.Round(a * top.A / 255.0 + b * (1 - top.A / 255.0));
        return Color.FromRgb(Mix(top.R, below.R), Mix(top.G, below.G), Mix(top.B, below.B));
    }
}
