using System;
using System.Buffers.Binary;

namespace MicMute;

/// <summary>Reads one keyboard event from the bytes Windows delivers (RAWINPUT with RAWKEYBOARD).</summary>
internal static class RawKeyboardPacket
{
    public const int Capacity = 128;

    public static int HeaderSize => 8 + 2 * IntPtr.Size;

    public static bool TryRead(ReadOnlySpan<byte> buffer, uint bytesRead, uint reportedSize, out int vk, out bool isDown)
    {
        vk = 0;
        isDown = false;
        int headerSize = HeaderSize;
        // Check the sizes before reading anything. UINT_MAX is GetRawInputData's way to report a failure.
        if (bytesRead == uint.MaxValue || bytesRead < headerSize + 16 || bytesRead > buffer.Length ||
            reportedSize > buffer.Length || reportedSize < bytesRead) return false;
        if (BinaryPrimitives.ReadInt32LittleEndian(buffer) != 1 || BinaryPrimitives.ReadUInt32LittleEndian(buffer[4..]) != bytesRead)
            return false;

        ReadOnlySpan<byte> keyboard = buffer[headerSize..];
        ushort flags = BinaryPrimitives.ReadUInt16LittleEndian(keyboard[2..]);
        int key = BinaryPrimitives.ReadUInt16LittleEndian(keyboard[6..]);
        int message = BinaryPrimitives.ReadInt32LittleEndian(keyboard[8..]);
        bool down = (flags & 1) == 0;
        if (key == 0 || key >= 255 || (down ? (message != 0 && message != 0x100 && message != 0x104) : (message != 0 && message != 0x101 && message != 0x105)))
            return false;
        // Left and right modifiers arrive as the same key; tell them apart.
        if (key == 0x10) key = BinaryPrimitives.ReadUInt16LittleEndian(keyboard) == 0x36 ? 0xA1 : 0xA0;
        else if (key == 0x11) key = (flags & 2) != 0 ? 0xA3 : 0xA2;
        else if (key == 0x12) key = (flags & 2) != 0 ? 0xA5 : 0xA4;
        vk = key;
        isDown = down;
        return true;
    }
}
