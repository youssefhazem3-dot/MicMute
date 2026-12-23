using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;

namespace MicMute.Tests;

internal static class IconCases
{
    public static void Run(Action<string, Action> test)
    {
        test("icons: every icon fits its grid, is drawn and is used", EveryIconIsDrawnAndUsed);
        test("icons: the windows take all icons from the set", NoOtherDrawings);
        test("icons: the tray icon is clear on its taskbar at every size", TrayIconIsClear);
        test("icons: the program's icon is the current drawing in every size", ProgramIconIsCurrent);
    }

    private static string Xaml(string window)
    {
        using var reader = new StreamReader(typeof(AppIcon).Assembly.GetManifestResourceStream($"MicMute.{window}.xaml")!);
        return reader.ReadToEnd();
    }

    private static readonly string[] Windows = { "MainWindow", "SettingsWindow", "OsdWindow" };

    private static void EveryIconIsDrawnAndUsed()
    {
        string xaml = string.Concat(Windows.Select(Xaml));
        var fromCode = new[] { IconKind.Window, IconKind.Quit, IconKind.Moon, IconKind.Warning }; // tray menu, light theme, problems
        foreach (IconKind kind in Enum.GetValues<IconKind>())
        {
            var visual = new DrawingVisual();
            using (DrawingContext context = visual.RenderOpen()) IconShapes.Draw(context, kind, Brushes.White);
            Rect bounds = visual.ContentBounds;
            Check.True(!bounds.IsEmpty && bounds.Left >= 0 && bounds.Top >= 0 && bounds.Right <= IconShapes.Grid && bounds.Bottom <= IconShapes.Grid, $"{kind} leaves its grid: {bounds}");
            Check.True(Math.Max(bounds.Width, bounds.Height) >= 15, $"{kind} is smaller than the others: {bounds}");
            Point middle = new(bounds.Left + bounds.Width / 2, bounds.Top + bounds.Height / 2);
            Check.True((middle - new Point(12, 12)).Length <= 1.6, $"{kind} is off center: {middle}");
            Check.True(xaml.Contains($"Kind=\"{kind}\"") || fromCode.Contains(kind), kind + " is not used");
        }
    }

    private static void NoOtherDrawings()
    {
        foreach (string window in Windows)
        {
            // Short paths are arrows, the check mark in lists and the window buttons.
            var others = Regex.Matches(Xaml(window), "Data=\"([^\"]+)\"").Select(m => m.Groups[1].Value).Where(d => d.Length > 30).ToList();
            Check.Equal(0, others.Count, window + " has its own drawing: " + others.FirstOrDefault());
        }
    }

    private static double Brightness(System.Drawing.Color c) => (0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B) / 255;

    private static void TrayIconIsClear()
    {
        foreach (int size in new[] { 16, 20, 24, 32, 40 })
            foreach (bool light in new[] { false, true })
            {
                double taskbar = light ? 0.93 : 0.11;
                using System.Drawing.Bitmap live = IconShapes.RenderTrayIcon(size, isMuted: false, light), muted = IconShapes.RenderTrayIcon(size, isMuted: true, light);
                int solid = 0, discPixels = 0, glyphPixels = 0, red = 0, white = 0;
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                    {
                        System.Drawing.Color a = live.GetPixel(x, y), b = muted.GetPixel(x, y);
                        if (a.A > 200)
                        {
                            solid++;
                            if (Math.Abs(Brightness(a) - taskbar) > 0.5) discPixels++; else glyphPixels++;
                        }
                        if (b.A > 200 && b.R > 180 && b.G < 120) red++;
                        if (b.A > 200 && b.G > 200) white++;
                    }
                string where = $"{size} px on a {(light ? "light" : "dark")} taskbar";
                Check.True(solid > size * size * 0.7, where + ": the disc must fill the space");
                Check.True(discPixels > solid * 0.55, where + ": the disc must stand out from the taskbar");
                Check.True(glyphPixels > solid * 0.15, where + ": the microphone must be visible");
                Check.True(red > solid * 0.4 && white > solid * 0.12, $"{where}: muted must be red with a white icon ({red}, {white} of {solid})");
                Check.Equal(0, (int)live.GetPixel(0, 0).A, where + ": the corners must be empty");
            }
    }

    private static void ProgramIconIsCurrent()
    {
        using Stream stream = typeof(App).Assembly.GetManifestResourceStream("MicMute.app.ico")!;
        var file = new byte[stream.Length];
        stream.ReadExactly(file);
        Check.Equal(AppIconFile.Sizes.Length, (int)BitConverter.ToUInt16(file, 4), "pictures in app.ico");
        for (int i = 0; i < AppIconFile.Sizes.Length; i++)
        {
            int entry = 6 + 16 * i, size = AppIconFile.Sizes[i];
            Check.Equal(size == 256 ? 0 : size, (int)file[entry]);
            using var picture = new System.Drawing.Bitmap(new MemoryStream(file, BitConverter.ToInt32(file, entry + 12), BitConverter.ToInt32(file, entry + 8)));
            using System.Drawing.Bitmap drawing = AppIconFile.Draw(size);
            int different = 0;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    System.Drawing.Color a = picture.GetPixel(x, y), b = drawing.GetPixel(x, y);
                    if (Math.Abs(a.A - b.A) + Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B) > 24) different++;
                }
            Check.True(different <= size * size / 100, $"{size} px: {different} pixels differ; see AppIconFile");
        }
        using Stream again = typeof(App).Assembly.GetManifestResourceStream("MicMute.app.ico")!;
        using var icon = new System.Drawing.Icon(again, 16, 16);
        Check.Equal(16, icon.Width, "Windows must be able to read it");
    }
}
