using System;
using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace MicMute;

/// <summary>
/// Notices once that a window with higher rights than MicMute is in front. Windows hides every key press from
/// MicMute there, so the shortcut does nothing, and the user should not find that out while believing to be muted.
/// </summary>
/// <remarks>
/// Windows only sends a note after another window has come to the front; nothing waits for MicMute and no key press
/// is involved. Once the user has been told, the notes are switched off again.
/// </remarks>
internal sealed class AdminWindowWatcher : IDisposable
{
    // Long enough to skip windows that only flash by, and to see whether key presses still arrive.
    internal static readonly TimeSpan Delay = TimeSpan.FromSeconds(2);

    private readonly Action _found;
    private readonly Func<long> _lastKeyTick;
    private readonly Func<IntPtr, bool> _hasHigherRights;
    private readonly DispatcherTimer _timer;
    private readonly WinEventProc _callback; // kept alive for as long as Windows may call it
    private IntPtr _registration;
    private IntPtr _window;
    private long _cameToFrontTick;

    /// <param name="found">Called once, on the dispatcher's thread.</param>
    /// <param name="lastKeyTick">When MicMute last saw any key: if it sees keys, nothing is blocked.</param>
    public AdminWindowWatcher(Dispatcher dispatcher, Action found, Func<long> lastKeyTick, Func<IntPtr, bool>? hasHigherRights = null)
    {
        _found = found;
        _lastKeyTick = lastKeyTick;
        _hasHigherRights = hasHigherRights ?? HasHigherRights;
        _timer = new DispatcherTimer(DispatcherPriority.Background, dispatcher) { Interval = Delay };
        _timer.Tick += (_, _) => Look(GetForegroundWindow());
        _callback = (_, _, window, _, _, _, _) => CameToFront(window);
    }

    public bool IsWatching => _registration != IntPtr.Zero;

    /// <summary>Must be called on the dispatcher's thread, which then receives the notes.</summary>
    public void Start()
    {
        if (IsWatching) return;
        _registration = SetWinEventHook(EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND, IntPtr.Zero, _callback, 0, 0, WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS);
        CameToFront(GetForegroundWindow());
    }

    public void Stop()
    {
        _timer.Stop();
        if (!IsWatching) return;
        UnhookWinEvent(_registration);
        _registration = IntPtr.Zero;
    }

    public void Dispose() => Stop();

    internal void CameToFront(IntPtr window)
    {
        _window = window;
        _cameToFrontTick = Environment.TickCount64;
        _timer.Stop();
        _timer.Start();
    }

    internal void Look(IntPtr front)
    {
        _timer.Stop();
        if (front == IntPtr.Zero || front != _window || _lastKeyTick() > _cameToFrontTick || !_hasHigherRights(front)) return;
        Stop();
        _found();
    }

    /// <summary>True when Windows keeps the window's input from this program. Unknown counts as no.</summary>
    internal static bool HasHigherRights(IntPtr window)
    {
        if (GetWindowThreadProcessId(window, out uint id) == 0 || id == (uint)Environment.ProcessId) return false;
        IntPtr process = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, id);
        if (process == IntPtr.Zero) return false;
        try
        {
            int? level = IntegrityLevel(process, out bool refused);
            return refused || level > IntegrityLevel(GetCurrentProcess(), out _);
        }
        finally { CloseHandle(process); }
    }

    /// <param name="refused">Windows does not even tell a program with normal rights about one with higher rights.</param>
    private static int? IntegrityLevel(IntPtr process, out bool refused)
    {
        refused = false;
        if (!OpenProcessToken(process, TOKEN_QUERY, out IntPtr token))
        {
            refused = Marshal.GetLastWin32Error() == ERROR_ACCESS_DENIED;
            return null;
        }
        IntPtr label = Marshal.AllocHGlobal(LabelBytes);
        try
        {
            if (!GetTokenInformation(token, TokenIntegrityLevel, label, LabelBytes, out _)) return null;
            IntPtr sid = Marshal.ReadIntPtr(label);
            byte parts = Marshal.ReadByte(GetSidSubAuthorityCount(sid));
            return Marshal.ReadInt32(GetSidSubAuthority(sid, (uint)(parts - 1)));
        }
        finally
        {
            Marshal.FreeHGlobal(label);
            CloseHandle(token);
        }
    }

    private const uint EVENT_SYSTEM_FOREGROUND = 0x0003;
    private const uint WINEVENT_OUTOFCONTEXT = 0x0000;
    private const uint WINEVENT_SKIPOWNPROCESS = 0x0002;
    private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
    private const uint TOKEN_QUERY = 0x0008;
    private const int TokenIntegrityLevel = 25;
    private const int LabelBytes = 128;
    private const int ERROR_ACCESS_DENIED = 5;

    private delegate void WinEventProc(IntPtr registration, uint change, IntPtr window, int objectId, int childId, uint thread, uint time);

    [DllImport("user32.dll")]
    private static extern IntPtr SetWinEventHook(uint first, uint last, IntPtr module, WinEventProc callback, uint process, uint thread, uint flags);

    [DllImport("user32.dll")]
    private static extern bool UnhookWinEvent(IntPtr registration);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentProcess();

    [DllImport("kernel32.dll")]
    private static extern IntPtr OpenProcess(uint access, bool inherit, uint id);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);

    [DllImport("advapi32.dll")]
    private static extern bool GetTokenInformation(IntPtr token, int kind, IntPtr data, int size, out int needed);

    [DllImport("advapi32.dll")]
    private static extern IntPtr GetSidSubAuthority(IntPtr sid, uint index);

    [DllImport("advapi32.dll")]
    private static extern IntPtr GetSidSubAuthorityCount(IntPtr sid);
}
