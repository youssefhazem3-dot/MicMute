using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Input;

namespace MicMute;

/// <summary>
/// Notices the shortcut without ever standing between the keyboard and other programs.
/// </summary>
/// <remarks>
/// Windows sends this class a copy of each key press (Raw Input) that nobody waits for. Never use a keyboard or
/// mouse hook here: Windows holds every key back, for all programs, until each hook has answered. The hook MicMute
/// had until v1.0.15 delayed single keys by 5 to 10 ms while its windows were being drawn, and every key by about
/// 20 ms, at worst 300 ms, while a high-priority game used the whole processor.
/// The shortcut is not reserved either, so the program in front still receives the key.
/// </remarks>
public sealed class HotkeyManager : IDisposable
{
    public const Key MouseMiddleKey = Key.NoName;
    public const Key MouseXButton1Key = Key.Pa1;
    public const Key MouseXButton2Key = Key.OemClear;

    // Raw Input could report mouse buttons only together with every mouse movement, up to 8000 times a second.
    private const int MousePollMs = 4;
    private const int KeyPollMs = 16;

    private sealed record Binding(int Vk, Key Key, ModifierKeys Modifiers);
    private static readonly Binding Unbound = new(0, Key.None, ModifierKeys.None);

    private readonly Thread _thread;
    private volatile Binding _binding = Unbound;
    private volatile bool _disposed;
    private IntPtr _window;

    // Input thread only.
    private readonly HotkeyState _state = new();
    private readonly HotkeyModifiers _modifiers = new();
    private bool _keyboardEventsMissing;
    private long _lastKeyTick;

    /// <summary>Raised on the input thread, so muting does not wait for the windows to finish drawing.</summary>
    public event Action? HotkeyPressed;
    /// <summary>Raised on the input thread once the shortcut is let go.</summary>
    public event Action? HotkeyReleased;

    /// <summary>When any key was last seen (Environment.TickCount64). Only the time is kept, not the key.</summary>
    public long LastKeyTick => Volatile.Read(ref _lastKeyTick);

    public HotkeyManager()
    {
        using var ready = new ManualResetEventSlim();
        // Above normal, so a click on a mouse button is not missed while a game uses the whole processor. The
        // thread sleeps almost all the time.
        _thread = new Thread(() => Run(ready)) { IsBackground = true, Priority = ThreadPriority.AboveNormal, Name = "MicMute_Input" };
        _thread.Start();
        ready.Wait();
        if (_window == IntPtr.Zero) throw new InvalidOperationException("Could not listen for the shortcut.");
    }

    public static int ToVirtualKey(Key key) => key switch
    {
        MouseMiddleKey => 0x04,
        MouseXButton1Key => 0x05,
        MouseXButton2Key => 0x06,
        // Placeholders WPF reports instead of the real key; they never arrive from the keyboard.
        Key.System or Key.ImeProcessed or Key.DeadCharProcessed => 0,
        _ => KeyInterop.VirtualKeyFromKey(key)
    };

    public bool Register(Key key, ModifierKeys modifiers)
    {
        if (_disposed) return false;
        int vk = ToVirtualKey(key);
        if (vk <= 0 || vk >= 255 || ((int)modifiers & ~15) != 0) return false;
        Binding current = _binding;
        if (current.Vk == vk && current.Key == key && current.Modifiers == modifiers) return true;
        Apply(new Binding(vk, key, modifiers));
        return true;
    }

    public void Unregister() => Apply(Unbound);

    /// <summary>Starts listening afresh, for example after the PC was asleep.</summary>
    public void Refresh() => Apply(_binding with { });

    private void Apply(Binding binding)
    {
        _binding = binding;
        PostMessage(_window, WM_NULL, IntPtr.Zero, IntPtr.Zero); // wakes the input thread
    }

    private void Run(ManualResetEventSlim ready)
    {
        // A window that is never shown; it only gives Windows an address for the keyboard events.
        _window = CreateWindowEx(0, "STATIC", "MicMute input", 0, 0, 0, 0, 0, HWND_MESSAGE, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        if (_window == IntPtr.Zero) DiagnosticLogger.LogWarning($"The input window could not be created (error {Marshal.GetLastWin32Error()})");
        else ChangeWindowMessageFilterEx(_window, WM_INPUT, MSGFLT_ALLOW, IntPtr.Zero);
        bool started = _window != IntPtr.Zero;
        ready.Set();
        if (!started) return;

        Binding applied = Unbound;
        while (!_disposed)
        {
            try
            {
                if (!ReferenceEquals(applied, _binding))
                {
                    applied = _binding;
                    Listen(applied);
                }
                uint woken = MsgWaitForMultipleObjectsEx(0, IntPtr.Zero, PollDelay(applied.Vk), QS_ALLINPUT, MWMO_INPUTAVAILABLE);
                if (woken == WAIT_FAILED) Thread.Sleep(KeyPollMs); // never take processor time from a game by spinning
                if (woken is WAIT_TIMEOUT or WAIT_FAILED)
                {
                    LookAtKey(applied);
                    continue;
                }
                while (ReferenceEquals(applied, _binding) && PeekMessage(out MSG message, IntPtr.Zero, 0, 0, PM_REMOVE))
                {
                    if (message.message == WM_INPUT) OnKeyboardEvent(applied, message.lParam);
                    DispatchMessage(ref message);
                }
            }
            catch (Exception ex) { DiagnosticLogger.LogError("The shortcut could not be handled", ex); }
        }
        ReceiveKeyboardEvents(false);
        DestroyWindow(_window);
    }

    private void Listen(Binding binding)
    {
        bool usesKeyboard = binding.Vk != 0 && !IsMouseButton(binding.Vk);
        bool received = ReceiveKeyboardEvents(usesKeyboard);
        _keyboardEventsMissing = usesKeyboard && !received;
        if (_keyboardEventsMissing) DiagnosticLogger.LogWarning($"No keyboard events (error {Marshal.GetLastWin32Error()}); looking at the key regularly instead");
        _modifiers.Reset(IsKeyDown);
        Raise(_state.Bind(binding.Vk, binding.Modifiers, IsKeyDown(binding.Vk), Now));
    }

    /// <summary>
    /// How long to sleep without an event. An idle keyboard shortcut needs no timer at all; a held one is checked
    /// in case its release gets lost.
    /// </summary>
    private uint PollDelay(int vk)
    {
        if (vk == 0) return INFINITE;
        if (IsMouseButton(vk)) return MousePollMs;
        return _keyboardEventsMissing || _state.IsHeld ? KeyPollMs : INFINITE;
    }

    private void LookAtKey(Binding binding)
    {
        bool isDown = IsKeyDown(binding.Vk);
        if (IsMouseButton(binding.Vk) || _keyboardEventsMissing)
        {
            Raise(_state.Report(binding.Vk, isDown, isDown ? PhysicalModifiers() : ModifierKeys.None, Now));
            return;
        }
        // Events that are still waiting are older than what was just seen: they go first. Otherwise a waiting
        // repeat of a key that is up by now would count as a new press.
        if (PeekMessage(out _, IntPtr.Zero, 0, 0, PM_NOREMOVE)) return;
        Raise(_state.Verify(isDown, Now));
    }

    private void OnKeyboardEvent(Binding binding, IntPtr rawInput)
    {
        Span<byte> buffer = stackalloc byte[RawKeyboardPacket.Capacity];
        uint size = (uint)buffer.Length;
        uint bytes = GetRawInputData(rawInput, RID_INPUT, ref MemoryMarshal.GetReference(buffer), ref size, (uint)RawKeyboardPacket.HeaderSize);
        if (!RawKeyboardPacket.TryRead(buffer, bytes, size, out int vk, out bool down)) return;
        Volatile.Write(ref _lastKeyTick, Environment.TickCount64);
        _modifiers.Observe(vk, down);
        if (vk != binding.Vk) return;
        if (down && !_state.IsHeld) _modifiers.Synchronize(IsKeyDown);
        Raise(_state.Report(vk, down, _modifiers.Current, Now));
    }

    private void Raise(HotkeyChange change)
    {
        if (change == HotkeyChange.Pressed) HotkeyPressed?.Invoke();
        else if (change == HotkeyChange.Released) HotkeyReleased?.Invoke();
    }

    private bool ReceiveKeyboardEvents(bool on) => RegisterRawInputDevices(
        new[] { new RAWINPUTDEVICE { usUsagePage = 1, usUsage = 6, dwFlags = on ? RIDEV_INPUTSINK : RIDEV_REMOVE, hwndTarget = on ? _window : IntPtr.Zero } },
        1, (uint)Marshal.SizeOf<RAWINPUTDEVICE>());

    private static uint Now => unchecked((uint)Environment.TickCount);
    private static bool IsMouseButton(int vk) => vk is >= 0x04 and <= 0x06;
    private static bool IsKeyDown(int vk) => vk != 0 && (GetAsyncKeyState(vk) & 0x8000) != 0;

    private static ModifierKeys PhysicalModifiers() =>
        (IsKeyDown(0x11) ? ModifierKeys.Control : ModifierKeys.None) |
        (IsKeyDown(0x12) ? ModifierKeys.Alt : ModifierKeys.None) |
        (IsKeyDown(0x10) ? ModifierKeys.Shift : ModifierKeys.None) |
        (IsKeyDown(0x5B) || IsKeyDown(0x5C) ? ModifierKeys.Windows : ModifierKeys.None);

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        HotkeyPressed = null;
        HotkeyReleased = null;
        PostMessage(_window, WM_NULL, IntPtr.Zero, IntPtr.Zero);
        if (Thread.CurrentThread != _thread) _thread.Join(1000);
    }

    private const uint WM_NULL = 0x0000;
    private const uint WM_INPUT = 0x00FF;
    private const uint RID_INPUT = 0x10000003;
    private const uint RIDEV_REMOVE = 0x00000001;
    private const uint RIDEV_INPUTSINK = 0x00000100;
    private const uint MSGFLT_ALLOW = 1;
    private const uint QS_ALLINPUT = 0x04FF;
    private const uint MWMO_INPUTAVAILABLE = 0x0004;
    private const uint WAIT_TIMEOUT = 258;
    private const uint WAIT_FAILED = uint.MaxValue;
    private const uint INFINITE = uint.MaxValue;
    private const uint PM_NOREMOVE = 0;
    private const uint PM_REMOVE = 1;
    private static readonly IntPtr HWND_MESSAGE = new(-3);

    [StructLayout(LayoutKind.Sequential)]
    private struct RAWINPUTDEVICE
    {
        public ushort usUsagePage;
        public ushort usUsage;
        public uint dwFlags;
        public IntPtr hwndTarget;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MSG
    {
        public IntPtr hwnd;
        public uint message;
        public IntPtr wParam;
        public IntPtr lParam;
        public uint time;
        public int x;
        public int y;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateWindowEx(uint exStyle, string className, string windowName, uint style, int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);

    [DllImport("user32.dll")]
    private static extern bool DestroyWindow(IntPtr window);

    [DllImport("user32.dll")]
    private static extern uint MsgWaitForMultipleObjectsEx(uint count, IntPtr handles, uint milliseconds, uint wakeMask, uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool PeekMessage(out MSG message, IntPtr window, uint first, uint last, uint remove);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr DispatchMessage(ref MSG message);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool PostMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool ChangeWindowMessageFilterEx(IntPtr window, uint message, uint action, IntPtr status);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterRawInputDevices(RAWINPUTDEVICE[] devices, uint count, uint size);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint GetRawInputData(IntPtr rawInput, uint command, ref byte data, ref uint size, uint headerSize);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vk);
}
