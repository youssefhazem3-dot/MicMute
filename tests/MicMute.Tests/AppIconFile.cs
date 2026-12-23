using System;
using System.Collections.Generic;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace MicMute.Tests;

/// <summary>
/// Draws the program's icon from the same microphone as all other icons: a dark tile with a red slash. To write it
/// again after changing the drawing, run the tests with <c>--write-icon src/MicMute/Assets/app.ico</c>.
/// </summary>
internal static class AppIconFile
{
    internal static readonly int[] Sizes = { 16, 20, 24, 32, 40, 48, 64, 128, 256 };

    internal static System.Drawing.Bitmap Draw(int pixels)
    {
        bool small = pixels <= 32; // thicker lines, a larger microphone and no foot
        var tile = Solid(0x26, 0x26, 0x2A);
        var edge = new Pen(Solid(0x48, 0x48, 0x4F), small ? 8 : 4);
        var microphone = Solid(0xF4, 0xF4, 0xF5);
        var slash = Solid(0xFF, 0x5A, 0x5F);
        return IconShapes.Render(pixels, 256, context =>
        {
            double margin = small ? 4 : 6;
            context.DrawRoundedRectangle(tile, edge, new Rect(margin, margin, 256 - 2 * margin, 256 - 2 * margin), small ? 56 : 58, small ? 56 : 58);
            double scale = small ? 9 : 7.75;
            context.PushTransform(new MatrixTransform(scale, 0, 0, scale, small ? 20 : 35, small ? 20 : 34));
            IconShapes.DrawMicrophone(context, microphone, capsule: small ? 7.6 : 7.2, line: small ? 2.3 : 1.7, foot: !small);
            IconShapes.DrawSlash(context, slash, tile, line: small ? 2.7 : 1.95, gap: small ? 2.8 : 2.2);
            context.Pop();
        });
    }

    /// <summary>An .ico file with one PNG picture per size.</summary>
    internal static byte[] Create()
    {
        List<byte[]> pictures = Sizes.Select(size =>
        {
            using System.Drawing.Bitmap bitmap = Draw(size);
            using var png = new MemoryStream();
            bitmap.Save(png, ImageFormat.Png);
            return png.ToArray();
        }).ToList();
        using var file = new MemoryStream();
        using var writer = new BinaryWriter(file);
        writer.Write((ushort)0);
        writer.Write((ushort)1);
        writer.Write((ushort)Sizes.Length);
        int offset = 6 + 16 * Sizes.Length;
        for (int i = 0; i < Sizes.Length; i++)
        {
            byte side = (byte)(Sizes[i] == 256 ? 0 : Sizes[i]);
            writer.Write(new byte[] { side, side, 0, 0 });
            writer.Write((ushort)1);
            writer.Write((ushort)32);
            writer.Write(pictures[i].Length);
            writer.Write(offset);
            offset += pictures[i].Length;
        }
        foreach (byte[] picture in pictures) writer.Write(picture);
        return file.ToArray();
    }

    private static SolidColorBrush Solid(byte red, byte green, byte blue)
    {
        var brush = new SolidColorBrush(Color.FromRgb(red, green, blue));
        brush.Freeze();
        return brush;
    }
}
