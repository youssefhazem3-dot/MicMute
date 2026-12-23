using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Input;
using System.Windows.Interop;

namespace MicMute.Tests;

static class HotkeyCases
{
    private const int V = 0x56;

    public static void Run(Action<string, Action> test)
    {
        test("input: MicMute has no way to hold back, change or create key presses", CannotInterfere);
        test("input: a real key press reaches the shortcut while the windows are busy", WorksWhileWindowsAreBusy);
        test("input: a real key still reaches the program in front", KeyReachesOtherPrograms);
        test("input: nothing runs while the shortcut is idle", SleepsWhileIdle);
        test("input: without keyboard events the shortcut is still noticed, as mouse buttons are", WorksWithoutEvents);
        test("hotkeys: configured shortcuts remain available to other Windows clients", SharesShortcutWithoutReservingIt);
        test("hotkeys: one press and one release, however long the key is held", () =>
        {
            var state = Bound();
            Check.Equal(HotkeyChange.Pressed, state.Report(V, true, ModifierKeys.None, 10));
            for (uint time = 20; time < 5000; time += 33)
            {
                Check.Equal(HotkeyChange.None, state.Report(V, true, ModifierKeys.None, time), "a repeat is not a press");
                Check.Equal(HotkeyChange.None, state.Verify(true, time + 16));
            }
            Check.Equal(HotkeyChange.Released, state.Report(V, false, ModifierKeys.None, 5010));
            Check.Equal(HotkeyChange.None, state.Report(V, false, ModifierKeys.None, 5020), "released once");
            Check.True(!state.IsHeld);
        });
        test("hotkeys: rapid presses all count", () =>
        {
            var state = Bound();
            for (uint time = 10; time < 110; time += 2)
            {
                Check.Equal(HotkeyChange.Pressed, state.Report(V, true, ModifierKeys.None, time));
                Check.Equal(HotkeyChange.Released, state.Report(V, false, ModifierKeys.None, time + 1));
            }
        });
        test("hotkeys: modifiers must match exactly", () =>
        {
            foreach (ModifierKeys required in Enum.GetValues<ModifierKeys>())
                for (int actual = 0; actual < 16; actual++)
                    Check.Equal(actual == (int)required ? HotkeyChange.Pressed : HotkeyChange.None, Bound(required).Report(V, true, (ModifierKeys)actual, 10));
        });
        test("hotkeys: releasing Ctrl during held Ctrl+V cannot activate V", () =>
        {
            var state = Bound();
            Check.Equal(HotkeyChange.None, state.Report(V, true, ModifierKeys.Control, 10), "Ctrl+V is not V");
            Check.Equal(HotkeyChange.None, state.Report(V, true, ModifierKeys.None, 40), "its repeat after letting go of Ctrl is not V either");
            Check.Equal(HotkeyChange.None, state.Report(V, false, ModifierKeys.None, 50), "nothing was pressed, so nothing is released");
            Check.Equal(HotkeyChange.Pressed, state.Report(V, true, ModifierKeys.None, 60), "the next plain V counts");
        });
        test("hotkeys: a lost release is noticed", () =>
        {
            var state = Bound();
            state.Report(V, true, ModifierKeys.None, 100);
            Check.Equal(HotkeyChange.None, state.Verify(true, 116));
            Check.Equal(HotkeyChange.Released, state.Verify(false, 132), "Windows shows the key as up");
            Check.Equal(HotkeyChange.Pressed, state.Report(V, true, ModifierKeys.None, 140), "the next press works at once");
        });
        test("low: a key Windows never shows as down is not released early", () =>
        {
            var state = Bound();
            Check.Equal(HotkeyChange.Pressed, state.Report(V, true, ModifierKeys.None, 1000));
            for (uint t = 1016; t < 2000; t += 16) Check.Equal(HotkeyChange.None, state.Verify(false, t)); // the longest repeat delay
            for (uint t = 2000; t < 4000; t += 33)
            {
                Check.Equal(HotkeyChange.None, state.Report(V, true, ModifierKeys.None, t), "a repeat is not a press");
                Check.Equal(HotkeyChange.None, state.Verify(false, t + 16));
            }
            Check.Equal(HotkeyChange.Released, state.Report(V, false, ModifierKeys.None, 4010), "the real release counts");
            state.Report(V, true, ModifierKeys.None, 5000);
            Check.Equal(HotkeyChange.Released, state.Verify(false, 6200), "but it cannot stay stuck forever");
        });
        test("hotkeys: changing the shortcut ends a hold and ignores keys that are already down", () =>
        {
            var state = Bound();
            state.Report(V, true, ModifierKeys.None, 10);
            Check.Equal(HotkeyChange.Released, state.Bind(0x57, ModifierKeys.None, isDown: true, 20), "push-to-talk must not stay open");
            Check.Equal(HotkeyChange.None, state.Report(0x57, true, ModifierKeys.None, 30), "the key used while recording is still down");
            Check.Equal(HotkeyChange.None, state.Report(0x57, false, ModifierKeys.None, 40));
            Check.Equal(HotkeyChange.Pressed, state.Report(0x57, true, ModifierKeys.None, 50));
            Check.Equal(HotkeyChange.None, state.Report(V, true, ModifierKeys.None, 60), "the old key does nothing");
            Check.Equal(HotkeyChange.Released, state.Bind(0, ModifierKeys.None, false, 70));
            Check.Equal(HotkeyChange.None, state.Report(0x57, true, ModifierKeys.None, 80), "no shortcut, no press");
        });
        test("hotkeys: the clock may wrap around while the key is held", () =>
        {
            var state = Bound();
            state.Report(V, true, ModifierKeys.None, uint.MaxValue - 100);
            Check.Equal(HotkeyChange.None, state.Verify(false, 500), "only 600 ms have passed");
            Check.Equal(HotkeyChange.Released, state.Verify(false, 1100));
        });
        test("hotkeys: mouse button sentinels map to native virtual keys", () =>
        {
            Check.Equal(0x04, HotkeyManager.ToVirtualKey(HotkeyManager.MouseMiddleKey));
            Check.Equal(0x05, HotkeyManager.ToVirtualKey(HotkeyManager.MouseXButton1Key));
            Check.Equal(0x06, HotkeyManager.ToVirtualKey(HotkeyManager.MouseXButton2Key));
            Check.Equal(0x70, HotkeyManager.ToVirtualKey(Key.F1));
        });
        test("fix 9: the Windows key is recorded as part of the shortcut", () =>
        {
            Check.Equal(ModifierKeys.Windows, UiBehavior.WithWindowsKey(ModifierKeys.None, k => k == Key.LWin));
            Check.Equal(ModifierKeys.Windows | ModifierKeys.Shift, UiBehavior.WithWindowsKey(ModifierKeys.Shift, k => k == Key.RWin));
            Check.Equal(ModifierKeys.Control, UiBehavior.WithWindowsKey(ModifierKeys.Control, _ => false));
            var state = new HotkeyState();
            state.Bind(0x4A, ModifierKeys.Windows, false, 0);
            Check.Equal(HotkeyChange.None, state.Report(0x4A, true, ModifierKeys.None, 10), "plain J must not toggle a Win+J shortcut");
            state.Report(0x4A, false, ModifierKeys.None, 20);
            Check.Equal(HotkeyChange.Pressed, state.Report(0x4A, true, ModifierKeys.Windows, 30));
        });
        test("low: input method and dead keys record the key that was pressed", () =>
        {
            Check.Equal(Key.K, UiBehavior.ResolvePressedKey(Key.ImeProcessed, Key.None, Key.K, Key.None));
            Check.Equal(Key.OemQuotes, UiBehavior.ResolvePressedKey(Key.DeadCharProcessed, Key.None, Key.None, Key.OemQuotes));
            Check.Equal(Key.F4, UiBehavior.ResolvePressedKey(Key.System, Key.F4, Key.None, Key.None));
            Check.Equal(Key.Insert, UiBehavior.ResolvePressedKey(Key.Insert, Key.None, Key.None, Key.None));
            foreach (Key placeholder in new[] { Key.ImeProcessed, Key.DeadCharProcessed, Key.System })
                Check.Equal(0, HotkeyManager.ToVirtualKey(placeholder), "a placeholder must be refused as a shortcut");
        });
        test("hotkeys: malformed raw input never reads stale keyboard bytes", RawPackets);
        test("hotkeys: generic modifier keys match required chord", () =>
        {
            var mods = new HotkeyModifiers();
            mods.Reset(vk => false);
            mods.Observe(0x11, true); // VK_CONTROL generic
            Check.Equal(ModifierKeys.Control, mods.Current, "VK_CONTROL maps to Control modifier");

            mods.Reset(vk => false);
            mods.Observe(0x10, true); // VK_SHIFT generic
            Check.Equal(ModifierKeys.Shift, mods.Current, "VK_SHIFT maps to Shift modifier");

            mods.Reset(vk => false);
            mods.Observe(0x12, true); // VK_MENU generic
            Check.Equal(ModifierKeys.Alt, mods.Current, "VK_MENU maps to Alt modifier");
        });
        test("hotkeys: modifier synchronize clears stale keys when physical state is up", () =>
        {
            var mods = new HotkeyModifiers();
            mods.Reset(vk => false);
            mods.Observe(0x10, true); // VK_SHIFT down
            mods.Observe(0x11, true); // VK_CONTROL down
            Check.Equal(ModifierKeys.Shift | ModifierKeys.Control, mods.Current);

            // Synchronize with physical state reporting all keys up
            mods.Synchronize(vk => false);
            Check.Equal(ModifierKeys.None, mods.Current, "Synchronize must clear modifiers when physical state is up");

            // Synchronize with Control actually down
            mods.Observe(0x11, true);
            mods.Observe(0x10, true);
            mods.Synchronize(vk => vk == 0x11);
            Check.Equal(ModifierKeys.Control, mods.Current, "Synchronize must retain physically held modifiers");
        });
        test("hotkeys: dedicated non-typing keys bound without modifiers trigger while sprinting or crouching in-game", () =>
        {
            foreach (int vk in new[] { 0x2D, 0x70, 0x05 }) // Insert, F1, Mouse 4
            {
                var state = new HotkeyState();
                state.Bind(vk, ModifierKeys.None, false, 0);
                foreach (ModifierKeys held in new[] { ModifierKeys.Shift, ModifierKeys.Control, ModifierKeys.Shift | ModifierKeys.Control })
                {
                    Check.Equal(HotkeyChange.Pressed, state.Report(vk, true, held, 10), $"vk 0x{vk:X2} with {held} held");
                    Check.Equal(HotkeyChange.Released, state.Report(vk, false, held, 20));
                }
                state.Bind(vk, ModifierKeys.Control, false, 100);
                Check.Equal(HotkeyChange.None, state.Report(vk, true, ModifierKeys.None, 110), "Ctrl+Insert must not trigger on plain Insert");
                state.Report(vk, false, ModifierKeys.None, 120);
                Check.Equal(HotkeyChange.Pressed, state.Report(vk, true, ModifierKeys.Control, 130));
            }
        });
    }

    private static HotkeyState Bound(ModifierKeys modifiers = ModifierKeys.None)
    {
        var state = new HotkeyState();
        state.Bind(V, modifiers, false, 0);
        return state;
    }

    /// <summary>Checks the program itself: Windows functions it does not name cannot be called.</summary>
    private static void CannotInterfere()
    {
        using var file = System.IO.File.OpenRead(typeof(App).Assembly.Location);
        using var image = new PEReader(file);
        MetadataReader code = image.GetMetadataReader();
        var native = code.MethodDefinitions.Select(code.GetMethodDefinition).Where(m => (m.Attributes & System.Reflection.MethodAttributes.PinvokeImpl) != 0)
            .Select(m => code.GetString(m.GetImport().Name)).ToHashSet();
        Check.True(native.Any(n => n.StartsWith("RegisterRawInputDevices")), "the list must be readable");
        foreach (string function in new[] { "SetWindowsHookEx", "RegisterHotKey", "BlockInput", "SendInput", "keybd_event", "mouse_event", "AttachThreadInput", "ClipCursor", "SetKeyboardState", "timeBeginPeriod", "SetPriorityClass" })
            Check.True(!native.Any(n => n.StartsWith(function, StringComparison.Ordinal)), function + " can delay or change what other programs receive");
    }

    // An F key no keyboard has; other programs do not react to it.
    private const Key TestKey = Key.F24;
    private const byte TestVk = 0x87;

    [DllImport("user32.dll")]
    private static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);

    private static void PressTestKey(bool down) => keybd_event(TestVk, 0, down ? 0u : 2u, UIntPtr.Zero);

    private static bool Until(Func<bool> reached)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (!reached()) { if (clock.ElapsedMilliseconds > 3000) return false; Thread.Sleep(2); }
        return true;
    }

    private static void WorksWhileWindowsAreBusy()
    {
        using var manager = new HotkeyManager();
        int pressed = 0, released = 0, thread = 0;
        manager.HotkeyPressed += () => { thread = Environment.CurrentManagedThreadId; Interlocked.Increment(ref pressed); };
        manager.HotkeyReleased += () => Interlocked.Increment(ref released);
        Check.True(manager.Register(TestKey, ModifierKeys.None));
        Thread.Sleep(50);
        try
        {
            // This thread stands in for the windows: it handles no messages at all meanwhile.
            for (int i = 1; i <= 20; i++)
            {
                PressTestKey(true);
                Check.True(Until(() => Volatile.Read(ref pressed) == i), $"press {i} must arrive although this thread is busy");
                if (i % 5 == 0) { for (int r = 0; r < 5; r++) { PressTestKey(true); Thread.Sleep(20); } } // held long enough to repeat
                Check.Equal(i, Volatile.Read(ref pressed), "repeats");
                PressTestKey(false);
                Check.True(Until(() => Volatile.Read(ref released) == i), $"release {i}");
            }
            Check.True(thread != Environment.CurrentManagedThreadId);

            manager.Unregister();
            Thread.Sleep(50);
            PressTestKey(true); Thread.Sleep(60); PressTestKey(false); Thread.Sleep(60);
            Check.Equal(20, pressed, "nothing while a new shortcut is being recorded");

            PressTestKey(true);
            Check.True(manager.Register(TestKey, ModifierKeys.None)); // as when recording ends: the key is still down
            Thread.Sleep(60); PressTestKey(true); Thread.Sleep(60);
            Check.Equal(20, pressed, "the key press that chose the shortcut must not mute");
            PressTestKey(false); Thread.Sleep(60); PressTestKey(true);
            Check.True(Until(() => Volatile.Read(ref pressed) == 21), "the next press must");
            manager.Unregister();
            Check.True(Until(() => Volatile.Read(ref released) == 21), "push-to-talk must close when the shortcut goes away while held");
        }
        finally { PressTestKey(false); }
    }

    private static void KeyReachesOtherPrograms()
    {
        using var manager = new HotkeyManager();
        int pressed = 0;
        manager.HotkeyPressed += () => Interlocked.Increment(ref pressed);
        manager.Register(TestKey, ModifierKeys.None);
        Thread.Sleep(50);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
        try
        {
            PressTestKey(true);
            // Windows updates this state only for keys that no program has swallowed.
            Check.True(Until(() => (GetAsyncKeyState(TestVk) & 0x8000) != 0), "the key must stay visible to everyone");
            Check.True(Until(() => Volatile.Read(ref pressed) == 1));
        }
        finally { PressTestKey(false); }
        Check.True(Until(() => (GetAsyncKeyState(TestVk) & 0x8000) == 0));
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RawDevice { public ushort Page, Usage; public uint Flags; public IntPtr Window; }

    [DllImport("user32.dll")]
    private static extern bool RegisterRawInputDevices(RawDevice[] devices, uint count, uint size);

    private static void WorksWithoutEvents()
    {
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        using var manager = new HotkeyManager();
        int pressed = 0, released = 0;
        manager.HotkeyPressed += () => Interlocked.Increment(ref pressed);
        manager.HotkeyReleased += () => Interlocked.Increment(ref released);
        manager.Register(TestKey, ModifierKeys.None);
        Thread.Sleep(50);
        Check.True(RegisterRawInputDevices(new[] { new RawDevice { Page = 1, Usage = 6, Flags = 1 } }, 1, (uint)Marshal.SizeOf<RawDevice>()), "switch the events off");
        typeof(HotkeyManager).GetField("_keyboardEventsMissing", flags)!.SetValue(manager, true);
        PostTestMessage(manager);
        try
        {
            for (int i = 1; i <= 5; i++)
            {
                PressTestKey(true);
                Check.True(Until(() => Volatile.Read(ref pressed) == i), $"press {i}");
                Thread.Sleep(80);
                Check.Equal(i, pressed, "one press, however long it is held");
                PressTestKey(false);
                Check.True(Until(() => Volatile.Read(ref released) == i), $"release {i}");
            }
        }
        finally { PressTestKey(false); }
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool PostMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

    /// <summary>Wakes the input thread, so it looks at its settings again.</summary>
    private static void PostTestMessage(HotkeyManager manager) => PostMessage(
        (IntPtr)typeof(HotkeyManager).GetField("_window", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(manager)!, 0, IntPtr.Zero, IntPtr.Zero);

    private static void SleepsWhileIdle()
    {
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        using var manager = new HotkeyManager();
        var state = (HotkeyState)typeof(HotkeyManager).GetField("_state", flags)!.GetValue(manager)!;
        uint Delay(int vk) => (uint)typeof(HotkeyManager).GetMethod("PollDelay", flags)!.Invoke(manager, new object[] { vk })!;
        manager.Register(TestKey, ModifierKeys.None);
        Thread.Sleep(50);
        Check.Equal(uint.MaxValue, Delay(TestVk), "an idle keyboard shortcut must sleep");
        Check.Equal(uint.MaxValue, Delay(0), "and so must no shortcut");
        Check.Equal(4u, Delay(0x06), "mouse buttons need the timer");
        try
        {
            PressTestKey(true);
            Check.True(Until(() => state.IsHeld));
            Check.Equal(16u, Delay(TestVk), "while held, a lost release must still be noticed");
        }
        finally { PressTestKey(false); }
        Check.True(Until(() => !state.IsHeld));
        Check.Equal(uint.MaxValue, Delay(TestVk), "and sleep again after the release");
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr window, int id);

    private static void SharesShortcutWithoutReservingIt()
    {
        // A message-only test window temporarily reserves an unused Ctrl+Shift+F13..F24 chord.
        using var window = new HwndSource(new HwndSourceParameters("MicMute shortcut coexistence regression")
        {
            ParentWindow = new IntPtr(-3), WindowStyle = 0, Width = 1, Height = 1
        });
        const int otherClientId = 19543;
        const uint modifiers = 2 | 4;
        uint key = 0;
        for (uint candidate = 0x7c; candidate <= 0x87; candidate++)
        {
            if (RegisterHotKey(window.Handle, otherClientId, modifiers, candidate)) { key = candidate; break; }
        }
        Check.True(key != 0, "could not find an unused diagnostic shortcut");
        try
        {
            using var observer = new HotkeyManager();
            Check.True(observer.Register(KeyInterop.KeyFromVirtualKey((int)key), ModifierKeys.Control | ModifierKeys.Shift),
                "MicMute must observe a shortcut even when another client already uses it");
            Check.True(UnregisterHotKey(window.Handle, otherClientId), "release diagnostic reservation");
            Check.True(RegisterHotKey(window.Handle, otherClientId, modifiers, key),
                "MicMute must not reserve the configured shortcut away from other clients");
        }
        finally { UnregisterHotKey(window.Handle, otherClientId); }
    }

    private static void RawPackets()
    {
        int header = RawKeyboardPacket.HeaderSize;
        uint packetSize = (uint)(header + 16);
        var bytes = new byte[RawKeyboardPacket.Capacity];
        void Set16(int at, ushort value) => BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(at), value);
        void Set32(int at, uint value) => BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(at), value);
        bool Read(uint read, uint size, out int vk, out bool down) => RawKeyboardPacket.TryRead(bytes, read, size, out vk, out down);
        Set32(0, 1);
        Set32(4, packetSize);
        Set16(header + 6, V);
        Set32(header + 8, 0x100);
        Check.True(Read(packetSize, 128, out int key, out bool isDown), "valid down");
        Check.Equal(V, key);
        Check.True(isDown, "make event");
        foreach (uint read in new[] { 0u, uint.MaxValue, (uint)header - 1, packetSize - 1, 129u })
            Check.True(!Read(read, 128, out _, out _), "invalid read length");
        Check.True(!Read(packetSize, packetSize - 1, out _, out _), "size mismatch");
        Check.True(!Read(packetSize, 129, out _, out _), "larger than the buffer");
        Set32(4, 128);
        Check.True(!Read(packetSize, 128, out _, out _), "truncated declared packet");
        Set32(4, packetSize);
        Set16(header + 2, 1);
        Set32(header + 8, 0x101);
        Check.True(Read(packetSize, 128, out _, out isDown) && !isDown, "valid release");
        Set16(header + 2, 0);
        Set32(header + 8, 0);
        Check.True(Read(packetSize, 128, out _, out isDown) && isDown, "message 0 accepted");
        foreach ((int generic, ushort scan, ushort flags, int expected) in new[] { (0x10, 0x2A, 0, 0xA0), (0x10, 0x36, 0, 0xA1), (0x11, 0x1D, 0, 0xA2), (0x11, 0x1D, 2, 0xA3), (0x12, 0x38, 0, 0xA4), (0x12, 0x38, 2, 0xA5) }.Select(x => (x.Item1, (ushort)x.Item2, (ushort)x.Item3, x.Item4)))
        {
            Set16(header, scan); Set16(header + 2, flags); Set16(header + 6, (ushort)generic);
            Check.True(Read(packetSize, 128, out key, out _));
            Check.Equal(expected, key, "left and right modifiers");
        }
        Set16(header + 6, 255);
        Check.True(!Read(packetSize, 128, out _, out _), "the filler part of a longer key code");
        Set32(0, 0);
        Check.True(!Read(packetSize, 128, out _, out _), "mouse rejected");
    }
}
