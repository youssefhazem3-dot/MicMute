using System;
using System.Windows.Input;

namespace MicMute;

internal enum HotkeyChange { None, Pressed, Released }

/// <summary>
/// Turns reports about a key into one press and one release of the shortcut, however long the key is held and
/// however often it repeats. Belongs to the input thread.
/// </summary>
internal sealed class HotkeyState
{
    // Longer than the slowest keyboard repeat delay (1 s). See _confirmed.
    private const int UnconfirmedHoldMs = 1200;

    private int _vk;
    private ModifierKeys _modifiers;
    private bool _held;
    private bool _activated; // false when the key went down with the wrong modifiers
    // Whether Windows' own key state has shown the key as down. While another program holds the key back it does
    // not, and then "up" there says nothing about the key.
    private bool _confirmed;
    private uint _lastDown;

    /// <summary>True from the press until the release.</summary>
    public bool IsHeld => _held;

    /// <summary>A key that is already down has to be released before it counts. Vk 0 means no shortcut.</summary>
    /// <returns>Released when the previous shortcut was still being held.</returns>
    public HotkeyChange Bind(int vk, ModifierKeys modifiers, bool isDown, uint time)
    {
        HotkeyChange change = Release();
        _vk = vk;
        _modifiers = modifiers;
        _held = _confirmed = vk != 0 && isDown;
        _lastDown = time;
        return change;
    }

    /// <summary>A keyboard event, or the regular look at a mouse button.</summary>
    public HotkeyChange Report(int vk, bool isDown, ModifierKeys modifiers, uint time)
    {
        if (_vk == 0 || vk != _vk) return HotkeyChange.None;
        if (!isDown) return Release();
        _lastDown = time;
        if (_held) return HotkeyChange.None;
        _held = true;
        _confirmed = false;
        // A press with the wrong modifiers uses up this hold: letting go of Ctrl while V stays down must not
        // turn Ctrl+V into a plain V.
        if (!ModifiersMatch(modifiers)) return HotkeyChange.None;
        _activated = true;
        return HotkeyChange.Pressed;
    }

    /// <summary>
    /// Compares a held key with Windows' own key state, in case its release was never reported, for example
    /// because an administrator window took over the keyboard.
    /// </summary>
    public HotkeyChange Verify(bool isDown, uint time)
    {
        if (!_held) return HotkeyChange.None;
        if (isDown)
        {
            _confirmed = true;
            return HotkeyChange.None;
        }
        return _confirmed || unchecked((int)(time - _lastDown)) >= UnconfirmedHoldMs ? Release() : HotkeyChange.None;
    }

    private HotkeyChange Release()
    {
        bool activated = _activated;
        _held = _activated = _confirmed = false;
        return activated ? HotkeyChange.Released : HotkeyChange.None;
    }

    private bool ModifiersMatch(ModifierKeys actual)
    {
        if (actual == _modifiers) return true;
        // When a dedicated non-typing key (e.g. Insert, F1..F24, Mouse 4/5, Pause, Home/End/PgUp/PgDn)
        // is bound without modifiers, allow it to trigger even while Shift/Ctrl/Alt are held in-game
        // (such as sprinting with Shift or crouching with Ctrl in Fortnite).
        return _modifiers == ModifierKeys.None && IsDedicatedNonTypingKey(_vk);
    }

    internal static bool IsDedicatedNonTypingKey(int vk) => vk switch
    {
        >= 0x04 and <= 0x06 => true, // MouseMiddle, MouseXButton1, MouseXButton2
        0x13 or 0x14 => true,        // Pause, CapsLock
        >= 0x21 and <= 0x2E => true, // PageUp, PageDown, End, Home, Arrow keys, Select, Print, Execute, PrintScreen, Insert, Delete
        0x5D => true,                // Apps / ContextMenu key
        >= 0x60 and <= 0x87 => true, // NumPad 0-9, Multiply/Add/Separator/Subtract/Decimal/Divide, F1-F24
        0x90 or 0x91 => true,        // NumLock, ScrollLock
        >= 0xA6 and <= 0xB7 => true, // Browser / Media / Launch keys
        _ => false
    };
}

/// <summary>Tracks modifiers in the order the keys were pressed, including both sides.</summary>
internal sealed class HotkeyModifiers
{
    private static readonly int[] ModifierVirtualKeys = { 0x10, 0x11, 0x12, 0xA0, 0xA1, 0xA2, 0xA3, 0xA4, 0xA5, 0x5B, 0x5C };
    private readonly bool[] _keys = new bool[256];

    public void Reset(Func<int, bool> isDown)
    {
        Array.Clear(_keys);
        foreach (int vk in ModifierVirtualKeys)
            _keys[vk] = isDown(vk);
    }

    public void Observe(int vk, bool down)
    {
        if (vk >= 0 && vk < _keys.Length) _keys[vk] = down;
    }

    /// <summary>Forgets modifiers whose release was never reported.</summary>
    public void Synchronize(Func<int, bool> isDown)
    {
        foreach (int vk in ModifierVirtualKeys)
        {
            if (_keys[vk] && !isDown(vk))
            {
                _keys[vk] = false;
            }
        }
    }

    public ModifierKeys Current =>
        ((_keys[0x10] || _keys[0xA0] || _keys[0xA1]) ? ModifierKeys.Shift : ModifierKeys.None) |
        ((_keys[0x11] || _keys[0xA2] || _keys[0xA3]) ? ModifierKeys.Control : ModifierKeys.None) |
        ((_keys[0x12] || _keys[0xA4] || _keys[0xA5]) ? ModifierKeys.Alt : ModifierKeys.None) |
        ((_keys[0x5B] || _keys[0x5C]) ? ModifierKeys.Windows : ModifierKeys.None);
}
