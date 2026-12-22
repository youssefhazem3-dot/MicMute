using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;
using System.Windows.Interop;

namespace MicMute.Tests;

static class HotkeyCases
{
    private const int V = 0x56;

    public static void Run(Action<string, Action> test)
    {
        test("hotkeys: configured shortcuts remain available to other Windows clients", SharesShortcutWithoutReservingIt);
        test("hotkeys: hold release signals once after activation", () =>
        {
            var state = Bound(ModifierKeys.Control);
            // Mismatching press must not arm release
            Check.True(!state.Observe(HotkeySource.Hook, V, true, ModifierKeys.None, 10), "mismatching press rejected");
            state.Observe(HotkeySource.Hook, V, false, ModifierKeys.None, 20);
            Check.True(!state.ConsumeRelease(), "unactivated hold release must not fire");

            // Valid native press/release arms and consumes release once
            Check.True(state.Observe(HotkeySource.Hook, V, true, ModifierKeys.Control, 30), "valid press");
            Check.True(!state.ConsumeRelease(), "still held");
            state.Observe(HotkeySource.Hook, V, false, ModifierKeys.Control, 40);
            Check.True(state.ConsumeRelease(), "release must fire once");
            Check.True(!state.ConsumeRelease(), "release must consume once");

            // Poll press/release arms and consumes release once
            state.Poll(V, false, ModifierKeys.Control, 45);
            Check.True(state.Poll(V, true, ModifierKeys.Control, 50), "poll press");
            state.Poll(V, false, ModifierKeys.Control, 60);
            Check.True(state.ConsumeRelease(), "poll release must fire once");
        });
        test("hotkeys: mouse button sentinels map to native virtual keys", () =>
        {
            Check.Equal(0x04, HotkeyManager.ToVirtualKey(HotkeyManager.MouseMiddleKey));
            Check.Equal(0x05, HotkeyManager.ToVirtualKey(HotkeyManager.MouseXButton1Key));
            Check.Equal(0x06, HotkeyManager.ToVirtualKey(HotkeyManager.MouseXButton2Key));
            Check.Equal(0x70, HotkeyManager.ToVirtualKey(Key.F1));
        });
        test("hotkeys: one activation across hold, repeats and engines", () =>
        {
            var state = Bound();
            Check.True(state.Observe(HotkeySource.Hook, V, true, ModifierKeys.None, 10), "first press");
            for (uint time = 10; time < 1000; time += 10)
            {
                Check.True(!state.Observe(HotkeySource.RawInput, V, true, ModifierKeys.None, time), "raw repeat");
                Check.True(!state.Observe(HotkeySource.Hook, V, true, ModifierKeys.None, time), "hook repeat");
                Check.True(!state.Poll(V, true, ModifierKeys.None, time), "poll duplicate");
            }
        });
        test("hotkeys: rapid physical presses are not debounced", () =>
        {
            var state = Bound();
            for (uint time = 10; time < 110; time += 10)
            {
                Check.True(state.Observe(HotkeySource.Hook, V, true, ModifierKeys.None, time), "distinct down");
                state.Observe(HotkeySource.Hook, V, false, ModifierKeys.None, time + 1);
            }
        });
        test("hotkeys: concurrent engines activate once", () =>
        {
            var state = Bound();
            int count = 0;
            Parallel.For(0, 300, i =>
            {
                bool activated = i % 3 == 0
                    ? state.Poll(V, true, ModifierKeys.None, 10)
                    : state.Observe(i % 3 == 1 ? HotkeySource.Hook : HotkeySource.RawInput, V, true, ModifierKeys.None, 10);
                if (activated) Interlocked.Increment(ref count);
            });
            Check.Equal(1, count);
        });
        test("hotkeys: exact modifier matching for every engine", () =>
        {
            foreach (ModifierKeys required in Enum.GetValues<ModifierKeys>())
            {
                for (int actual = 0; actual < 16; actual++)
                {
                    foreach (HotkeySource source in Enum.GetValues<HotkeySource>())
                    {
                        var state = Bound(required);
                        Check.Equal(actual == (int)required, state.Observe(source, V, true, (ModifierKeys)actual, 10));
                    }
                    var polled = Bound(required);
                    Check.Equal(actual == (int)required, polled.Poll(V, true, (ModifierKeys)actual, 10));
                }
            }
        });
        test("hotkeys: releasing Ctrl during held Ctrl+V cannot activate V", () =>
        {
            var state = Bound();
            Check.True(!state.Observe(HotkeySource.Hook, V, true, ModifierKeys.Control, 10), "Ctrl+V rejected");
            Check.True(!state.Observe(HotkeySource.RawInput, V, true, ModifierKeys.None, 11), "mismatch consumes hold");
            Check.True(!state.Poll(V, true, ModifierKeys.None, 12), "modifier release is not a new V press");
            state.Observe(HotkeySource.Hook, V, false, ModifierKeys.None, 20);
            Check.True(state.Observe(HotkeySource.Hook, V, true, ModifierKeys.None, 30), "next plain V accepted");
        });
        test("hotkeys: stale engine edges cannot reopen or release a later hold", () =>
        {
            var state = Bound();
            Check.True(state.Observe(HotkeySource.Hook, V, true, ModifierKeys.None, 10), "first down");
            state.Observe(HotkeySource.Hook, V, false, ModifierKeys.None, 20);
            Check.True(!state.Observe(HotkeySource.RawInput, V, true, ModifierKeys.None, 10), "delayed down after release");
            Check.True(state.Observe(HotkeySource.Hook, V, true, ModifierKeys.None, 30), "next press");
            state.Observe(HotkeySource.RawInput, V, false, ModifierKeys.None, 20);
            Check.True(!state.Observe(HotkeySource.RawInput, V, true, ModifierKeys.None, 30), "old up cannot release current hold");
        });
        test("hotkeys: poll cannot see stale up before hook key state updates", () =>
        {
            var state = Bound();
            state.Observe(HotkeySource.Hook, V, true, ModifierKeys.None, 10);
            state.Poll(V, false, ModifierKeys.None, 11);
            Check.True(!state.Observe(HotkeySource.RawInput, V, true, ModifierKeys.None, 10), "stale poll up cannot reopen hold");
            Check.True(!state.Poll(V, true, ModifierKeys.None, 12), "first physical sample confirms hold");
            state.Poll(V, false, ModifierKeys.None, 20);
            Check.True(!state.Observe(HotkeySource.RawInput, V, true, ModifierKeys.None, 15), "delayed repeat before observed release");
            Check.True(state.Poll(V, true, ModifierKeys.None, 30), "poll fallback next press");
        });
        test("hotkeys: unregister and rebind fence queued old input", () =>
        {
            var state = Bound();
            state.Unregister();
            Check.True(!state.Observe(HotkeySource.Hook, V, true, ModifierKeys.None, 10), "disabled hook");
            Check.True(!state.Poll(V, true, ModifierKeys.None, 10), "disabled poll");
            state.Register(V, ModifierKeys.Control, false, 50);
            Check.True(!state.Observe(HotkeySource.RawInput, V, true, ModifierKeys.Control, 40), "old queued event");
            Check.True(state.Observe(HotkeySource.Hook, V, true, ModifierKeys.Control, 60), "new binding");
            state.Register(0x57, ModifierKeys.None, true, 70);
            Check.True(!state.Poll(0x57, true, ModifierKeys.None, 80), "recording key remains held");
            state.Poll(0x57, false, ModifierKeys.None, 90);
            Check.True(state.Poll(0x57, true, ModifierKeys.None, 100), "new key after release");
            Check.True(!state.Poll(V, true, ModifierKeys.Control, 110), "old binding disabled");
        });
        test("hotkeys: poll cannot reopen after native up before async state updates", () =>
        {
            var state = Bound();
            state.Observe(HotkeySource.Hook, V, true, ModifierKeys.None, 10);
            state.Poll(V, true, ModifierKeys.None, 11);
            state.Observe(HotkeySource.Hook, V, false, ModifierKeys.None, 20);
            Check.True(!state.Poll(V, true, ModifierKeys.None, 21), "stale physical down after native up");
            state.Poll(V, false, ModifierKeys.None, 22);
            Check.True(state.Poll(V, true, ModifierKeys.None, 30), "new physical down");
        });
        test("hotkeys: same-tick native presses retain source ordering", () =>
        {
            var state = Bound();
            Check.True(state.Observe(HotkeySource.Hook, V, true, ModifierKeys.None, 10), "first down");
            state.Observe(HotkeySource.Hook, V, false, ModifierKeys.None, 10);
            Check.True(!state.Observe(HotkeySource.RawInput, V, true, ModifierKeys.None, 10), "same-tick delayed duplicate");
            Check.True(state.Observe(HotkeySource.Hook, V, true, ModifierKeys.None, 10), "same-source next down");
            state.Observe(HotkeySource.RawInput, V, false, ModifierKeys.None, 10);
            Check.True(!state.Observe(HotkeySource.Hook, V, true, ModifierKeys.None, 11), "old same-tick up did not release hold");
        });
        test("hotkeys: native timestamp wrap remains ordered", () =>
        {
            var state = new HotkeyState();
            state.Register(V, ModifierKeys.None, false, uint.MaxValue - 10);
            Check.True(state.Observe(HotkeySource.Hook, V, true, ModifierKeys.None, uint.MaxValue - 5), "before wrap");
            state.Observe(HotkeySource.Hook, V, false, ModifierKeys.None, 2);
            Check.True(!state.Observe(HotkeySource.RawInput, V, true, ModifierKeys.None, uint.MaxValue - 5), "old before-wrap duplicate");
            Check.True(state.Observe(HotkeySource.Hook, V, true, ModifierKeys.None, 5), "after wrap");
        });
        test("hotkey change: nothing runs while the shortcut is idle, only while it is held", PollsOnlyWhileHeld);
        test("low: a key swallowed by another program activates once however long it is held", SwallowedKeyActivatesOnce);
        test("fix 9: the Windows key is recorded as part of the shortcut", () =>
        {
            Check.Equal(ModifierKeys.Windows, UiBehavior.WithWindowsKey(ModifierKeys.None, k => k == Key.LWin));
            Check.Equal(ModifierKeys.Windows | ModifierKeys.Shift, UiBehavior.WithWindowsKey(ModifierKeys.Shift, k => k == Key.RWin));
            Check.Equal(ModifierKeys.Control, UiBehavior.WithWindowsKey(ModifierKeys.Control, _ => false));
            var state = new HotkeyState();
            state.Register(0x4A, ModifierKeys.Windows, false, 0);
            Check.True(!state.Observe(HotkeySource.Hook, 0x4A, true, ModifierKeys.None, 10), "plain J must not toggle a Win+J shortcut");
            state.Observe(HotkeySource.Hook, 0x4A, false, ModifierKeys.None, 20);
            Check.True(state.Observe(HotkeySource.Hook, 0x4A, true, ModifierKeys.Windows, 30));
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
        test("hotkeys: physical poll recovers hold after dropped native up without sticking", () =>
        {
            var state = Bound();
            Check.True(state.Observe(HotkeySource.Hook, V, true, ModifierKeys.None, 100), "hook down");
            state.Observe(HotkeySource.RawInput, V, true, ModifierKeys.None, 100); // Windows saw the key too
            // Native up is dropped/missed. Poll never saw down (e.g. fast tap).
            // Poll runs after 50ms and sees key is physically up.
            state.Poll(V, false, ModifierKeys.None, 150);
            // Verify hold was released and next press works immediately:
            Check.True(state.Observe(HotkeySource.Hook, V, true, ModifierKeys.None, 160), "recovered hold allows next press");
        });
        test("hotkeys: physical poll recovers after native up even without intermediate up sample", () =>
        {
            var state = Bound();
            Check.True(state.Observe(HotkeySource.Hook, V, true, ModifierKeys.None, 10), "first hook down");
            state.Observe(HotkeySource.Hook, V, false, ModifierKeys.None, 20);
            // Poller was busy and never saw up sample at 20-39ms.
            // Key is pressed down again at 70ms and only polled:
            Check.True(state.Poll(V, true, ModifierKeys.None, 70), "poll activates after release window expires");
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
            const int vkInsert = 0x2D;
            const int vkF1 = 0x70;
            const int vkMouse4 = 0x05;

            foreach (int dedicatedVk in new[] { vkInsert, vkF1, vkMouse4 })
            {
                var state = new HotkeyState();
                state.Register(dedicatedVk, ModifierKeys.None, false, 0);

                // Trigger while holding Shift (sprint)
                Check.True(state.Observe(HotkeySource.Hook, dedicatedVk, true, ModifierKeys.Shift, 10), $"vk 0x{dedicatedVk:X2} should trigger with Shift held");
                state.Observe(HotkeySource.Hook, dedicatedVk, false, ModifierKeys.Shift, 20);
                Check.True(state.ConsumeRelease(), $"vk 0x{dedicatedVk:X2} release should fire");

                // Trigger while holding Ctrl (crouch) via RawInput
                Check.True(state.Observe(HotkeySource.RawInput, dedicatedVk, true, ModifierKeys.Control, 30), $"vk 0x{dedicatedVk:X2} should trigger with Ctrl held");
                state.Observe(HotkeySource.RawInput, dedicatedVk, false, ModifierKeys.Control, 40);
                Check.True(state.ConsumeRelease(), $"vk 0x{dedicatedVk:X2} raw release should fire");

                // Trigger while holding Shift+Ctrl via Poll
                state.Poll(dedicatedVk, false, ModifierKeys.None, 45);
                Check.True(state.Poll(dedicatedVk, true, ModifierKeys.Shift | ModifierKeys.Control, 50), $"vk 0x{dedicatedVk:X2} should poll-trigger with Shift+Ctrl held");
                state.Poll(dedicatedVk, false, ModifierKeys.None, 60);
                Check.True(state.ConsumeRelease(), $"vk 0x{dedicatedVk:X2} poll release should fire");

                // Explicit modifier binding (e.g. Ctrl+Insert) must still require exact modifier match
                state.Register(dedicatedVk, ModifierKeys.Control, false, 100);
                Check.True(!state.Observe(HotkeySource.Hook, dedicatedVk, true, ModifierKeys.None, 110), "Ctrl+Insert must not trigger on plain Insert");
                state.Observe(HotkeySource.Hook, dedicatedVk, false, ModifierKeys.None, 120);
                Check.True(state.Observe(HotkeySource.Hook, dedicatedVk, true, ModifierKeys.Control, 130), "Ctrl+Insert triggers when Ctrl is held");
            }
        });
    }

    private static void SwallowedKeyActivatesOnce()
    {
        var state = Bound();
        int fired = state.Observe(HotkeySource.Hook, V, true, ModifierKeys.None, 1000) ? 1 : 0;
        int released = 0;
        void Poll(uint time)
        {
            if (state.Poll(V, false, ModifierKeys.None, time)) fired++;
            if (state.ConsumeRelease()) released++;
        }
        for (uint t = 1016; t < 2000; t += 16) Poll(t); // up to the longest repeat delay Windows offers
        for (uint t = 2000; t < 3000; t += 33) { if (state.Observe(HotkeySource.Hook, V, true, ModifierKeys.None, t)) fired++; Poll(t + 16); }
        Check.Equal(1, fired, "holding the key");
        Check.Equal(0, released, "still held");
        state.Observe(HotkeySource.Hook, V, false, ModifierKeys.None, 3010);
        Check.True(state.ConsumeRelease(), "the real release still counts");
        Check.True(!state.IsHeld);
    }

    private static void PollsOnlyWhileHeld()
    {
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        using var window = new HwndSource(new HwndSourceParameters("MicMute idle regression") { ParentWindow = new IntPtr(-3), WindowStyle = 0, Width = 1, Height = 1 });
        using var manager = new HotkeyManager(window.Handle);
        var delay = typeof(HotkeyManager).GetMethod("NextPollDelay", flags)!;
        var hook = typeof(HotkeyManager).GetField("_hookId", flags)!;
        var state = (HotkeyState)typeof(HotkeyManager).GetField("_state", flags)!.GetValue(manager)!;
        int Delay(int vk, bool mouse) => (int)delay.Invoke(manager, new object[] { vk, mouse })!;

        Check.True(manager.Register(Key.F24, ModifierKeys.None));
        Check.True((IntPtr)hook.GetValue(manager)! != IntPtr.Zero, "keyboard shortcuts use the hook");
        Check.Equal(Timeout.Infinite, Delay(0x87, false), "an idle keyboard shortcut must sleep");
        uint now = unchecked((uint)Environment.TickCount);
        state.Observe(HotkeySource.Hook, 0x87, true, ModifierKeys.None, now + 50);
        Check.Equal(16, Delay(0x87, false), "while held, a lost release must still be noticed");
        state.Observe(HotkeySource.Hook, 0x87, false, ModifierKeys.None, now + 90);
        Check.Equal(Timeout.Infinite, Delay(0x87, false), "and sleep again after the release");

        Check.True(manager.Register(HotkeyManager.MouseXButton2Key, ModifierKeys.None));
        Check.Equal(4, Delay(0x06, true), "mouse buttons still need the timer");
        Check.True((IntPtr)hook.GetValue(manager)! == IntPtr.Zero, "a mouse shortcut must not keep a global keyboard hook");
    }

    private static HotkeyState Bound(ModifierKeys modifiers = ModifierKeys.None)
    {
        var state = new HotkeyState();
        state.Register(V, modifiers, false, 0);
        return state;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr window, int id);

    private static void SharesShortcutWithoutReservingIt()
    {
        // No keys are injected and no clipboard/microphone/settings are touched.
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
            using var observer = new HotkeyManager(window.Handle);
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
        int header = 8 + 2 * IntPtr.Size;
        uint packetSize = (uint)(header + 16);
        IntPtr memory = Marshal.AllocHGlobal(128);
        try
        {
            for (int i = 0; i < 128; i++) Marshal.WriteByte(memory, i, 0);
            Marshal.WriteInt32(memory, 0, 1);
            Marshal.WriteInt32(memory, 4, (int)packetSize);
            Marshal.WriteInt16(memory, header + 6, V);
            Marshal.WriteInt32(memory, header + 8, 0x100);
            Check.True(RawKeyboardPacket.TryRead(memory, packetSize, 128, 128, out int vk, out bool down), "valid down");
            Check.Equal(V, vk);
            Check.True(down, "make event");
            foreach (uint read in new[] { 0u, uint.MaxValue, (uint)header - 1, packetSize - 1, 129u })
                Check.True(!RawKeyboardPacket.TryRead(memory, read, 128, 128, out _, out _), "invalid read length");
            Check.True(!RawKeyboardPacket.TryRead(memory, packetSize, packetSize - 1, 128, out _, out _), "size mismatch");
            Marshal.WriteInt32(memory, 4, 128);
            Check.True(!RawKeyboardPacket.TryRead(memory, packetSize, 128, 128, out _, out _), "truncated declared packet");
            Marshal.WriteInt32(memory, 4, (int)packetSize);
            Marshal.WriteInt16(memory, header + 2, 1);
            Marshal.WriteInt32(memory, header + 8, 0x101);
            Check.True(RawKeyboardPacket.TryRead(memory, packetSize, 128, 128, out _, out down) && !down, "valid release");
            Marshal.WriteInt16(memory, header + 2, 0);
            Marshal.WriteInt32(memory, header + 8, 0);
            Check.True(RawKeyboardPacket.TryRead(memory, packetSize, 128, 128, out _, out down) && down, "message 0 accepted");
            Marshal.WriteInt32(memory, 0, 0);
            Check.True(!RawKeyboardPacket.TryRead(memory, packetSize, 128, 128, out _, out _), "mouse rejected");
        }
        finally { Marshal.FreeHGlobal(memory); }
    }
}
