using System;
using System.Reflection;
using System.Runtime.InteropServices;

namespace MicMute;

/// <summary>Starts a program with the signed-in user's normal rights, even from an elevated process.</summary>
internal static class ShellLauncher
{
    private static readonly Guid ShellWindowsClass = new("9BA05972-F6A8-11CF-A442-00A0C90A8F39");
    private const int DesktopWindowClass = 8; // SWC_DESKTOP
    private const int NeedDispatch = 1;       // SWFO_NEEDDISPATCH
    private const int ShowNormal = 1;

    /// <summary>Asks the desktop (Explorer) to start the program, so it inherits Explorer's rights, not ours.</summary>
    public static bool TryStartAsDesktopUser(string path, string arguments)
    {
        object? windows = null, desktop = null, document = null, shell = null;
        try
        {
            Type? type = Type.GetTypeFromCLSID(ShellWindowsClass);
            windows = type == null ? null : Activator.CreateInstance(type);
            if (windows == null) return false;

            object?[] find = { 0, null, DesktopWindowClass, 0, NeedDispatch };
            var byRef = new ParameterModifier(find.Length) { [3] = true }; // the window handle comes back here
            desktop = windows.GetType().InvokeMember("FindWindowSW", BindingFlags.InvokeMethod, null, windows, find, new[] { byRef }, null, null);
            if (desktop == null) return false;
            document = Get(desktop, "Document");
            shell = Get(document!, "Application");
            string folder = System.IO.Path.GetDirectoryName(path) ?? string.Empty;
            shell!.GetType().InvokeMember("ShellExecute", BindingFlags.InvokeMethod, null, shell, new object[] { path, arguments, folder, "open", ShowNormal });
            return true;
        }
        catch (Exception ex)
        {
            DiagnosticLogger.LogError("Could not start MicMute through the desktop", (ex as TargetInvocationException)?.InnerException ?? ex);
            return false;
        }
        finally
        {
            foreach (object? item in new[] { shell, document, desktop, windows })
            {
                if (item != null && Marshal.IsComObject(item)) Marshal.ReleaseComObject(item);
            }
        }
    }

    private static object? Get(object target, string name) => target.GetType().InvokeMember(name, BindingFlags.GetProperty, null, target, null);
}
