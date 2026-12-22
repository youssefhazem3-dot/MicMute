using System;
using System.Drawing.Text;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;

namespace MicMute;

/// <summary>
/// The app's typeface, Figtree (Copyright 2022 The Figtree Project Authors, SIL Open Font License 1.1).
/// It is part of MicMute.exe, so nothing has to be installed or downloaded. Letters it does not have, such as
/// those in a Japanese microphone name, come from Windows' own fonts.
/// </summary>
/// <remarks>
/// Text is drawn with its true letter shapes (<c>TextHintingMode="Animated"</c>) instead of being bent to the pixel
/// grid, which gives smooth curves. Straight edges are then only clean at sizes where the tops of the letters happen
/// to end between two pixel rows. These four do, in every weight; a test draws them and checks.
/// </remarks>
public static class AppFont
{
    /// <summary>Descriptions, labels and badges.</summary>
    public const double Small = 11.2;

    /// <summary>Buttons, values and messages.</summary>
    public const double Normal = 12.2;

    /// <summary>Names of settings and sections, and the mute popup.</summary>
    public const double Title = 13.7;

    /// <summary>Dialog titles.</summary>
    public const double Large = 15.1;

    public static FontFamily Family { get; } = LoadFamily();

    private static FontFamily LoadFamily()
    {
        EnsurePackAddresses();
        return new FontFamily(new Uri("pack://application:,,,/MicMute;component/"), "./Assets/fonts/#Figtree, Segoe UI Variable Text, Segoe UI");
    }

    /// <summary>"pack:" addresses are unknown until WPF's Application class has been used once.</summary>
    private static void EnsurePackAddresses()
    {
        if (!UriParser.IsKnownScheme("pack")) RuntimeHelpers.RunClassConstructor(typeof(System.Windows.Application).TypeHandle);
    }

    private static PrivateFontCollection? _trayFonts;

    /// <summary>The same typeface for the tray menu, which is drawn by Windows Forms.</summary>
    internal static System.Drawing.Font CreateTrayFont(double pixels)
    {
        try
        {
            _trayFonts ??= LoadTrayFonts();
            return new System.Drawing.Font(_trayFonts.Families[0], (float)pixels, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Pixel);
        }
        catch (Exception ex)
        {
            DiagnosticLogger.LogError("Could not load the tray menu font", ex);
            return new System.Drawing.Font("Segoe UI", (float)pixels, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Pixel);
        }
    }

    private static PrivateFontCollection LoadTrayFonts()
    {
        EnsurePackAddresses();
        using Stream stream = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/MicMute;component/Assets/fonts/Figtree-Medium.ttf")).Stream;
        byte[] bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        IntPtr memory = Marshal.AllocCoTaskMem(bytes.Length); // GDI+ reads from it for as long as the app runs
        Marshal.Copy(bytes, 0, memory, bytes.Length);
        var fonts = new PrivateFontCollection();
        fonts.AddMemoryFont(memory, bytes.Length);
        return fonts;
    }
}
