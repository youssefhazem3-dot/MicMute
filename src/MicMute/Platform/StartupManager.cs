using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Win32;

namespace MicMute;

public static class StartupManager
{
    private const string RegistryKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string AppName = "MicMute";
    private const string TaskName = "MicMute";

    // Task Scheduler 2.0 constants.
    private const int RunLevelHighest = 1;
    private const int LogonInteractiveToken = 3;
    private const int TriggerLogon = 9;
    private const int ActionExecute = 0;
    private const int RegisterCreateOrUpdate = 6;
    private const int RegisterValidateOnly = 1;

    // Task Scheduler's defaults suit maintenance jobs, not a tray app: they stop it after 72 hours, refuse to
    // start it on battery, stop it when unplugged and run it below normal priority.
    internal const string NoTimeLimit = "PT0S";
    internal const int NormalPriority = 5; // 4-6 are normal priority; the default 7 is below normal

    /// <summary>Applies the startup choice. Returns false when Windows refused the change.</summary>
    public static bool SetStartup(bool runOnStartup, bool? runAsAdmin = null)
    {
        bool elevated = runAsAdmin ?? (AdminManager.IsRunningAsAdmin() || AdminManager.IsRunAsAdminConfigured());
        string exePath = AdminManager.GetExecutablePath();

        // Never write test runners or development hosts to real system startup
        if (IsTestHost(exePath)) return true;

        if (!runOnStartup)
        {
            bool entryRemoved = RemoveRegistryRun();
            bool taskRemoved = !IsScheduledTaskConfigured() || RemoveScheduledTask();
            return entryRemoved && taskRemoved;
        }

        if (elevated)
        {
            // Windows Explorer automatically suppresses elevated HKCU\Run registry entries at logon.
            // When running elevated or configured for Admin, use Windows Task Scheduler with highest privileges.
            if (IsScheduledTaskMatching(exePath) || CreateScheduledTask(exePath))
            {
                // Clean up redundant registry run value so Explorer doesn't attempt and discard it
                RemoveRegistryRun();
                return true;
            }

            // Only an administrator may create the task. Until the restart as administrator, use the Run key.
            DiagnosticLogger.LogWarning("Scheduled task was not created; using the registry Run key until MicMute runs as administrator.");
            return SetRegistryRun(exePath);
        }

        // Standard non-admin startup uses the standard HKCU Run key
        if (IsScheduledTaskConfigured()) RemoveScheduledTask();
        return SetRegistryRun(exePath);
    }

    public static bool IsStartupEnabled()
    {
        try
        {
            if (IsScheduledTaskConfigured()) return true;

            using RegistryKey? registryKey = Registry.CurrentUser.OpenSubKey(RegistryKeyPath, writable: false);
            return !string.IsNullOrEmpty(registryKey?.GetValue(AppName) as string);
        }
        catch (Exception ex)
        {
            DiagnosticLogger.LogError("IsStartupEnabled check failed", ex);
            return false;
        }
    }

    private static bool SetRegistryRun(string exePath)
    {
        try
        {
            string value = "\"" + exePath + "\"";
            using (RegistryKey? readKey = Registry.CurrentUser.OpenSubKey(RegistryKeyPath, writable: false))
            {
                if (string.Equals(readKey?.GetValue(AppName) as string, value, StringComparison.OrdinalIgnoreCase)) return true;
            }

            using RegistryKey registryKey = Registry.CurrentUser.CreateSubKey(RegistryKeyPath, writable: true);
            registryKey.SetValue(AppName, value);
            return true;
        }
        catch (Exception ex)
        {
            DiagnosticLogger.LogError("SetRegistryRun failed", ex);
            return false;
        }
    }

    private static bool RemoveRegistryRun()
    {
        try
        {
            using (RegistryKey? readKey = Registry.CurrentUser.OpenSubKey(RegistryKeyPath, writable: false))
            {
                if (readKey?.GetValue(AppName) == null) return true;
            }

            using RegistryKey? registryKey = Registry.CurrentUser.OpenSubKey(RegistryKeyPath, writable: true);
            registryKey?.DeleteValue(AppName, throwOnMissingValue: false);
            return true;
        }
        catch (Exception ex)
        {
            DiagnosticLogger.LogError("RemoveRegistryRun failed", ex);
            return false;
        }
    }

    private static bool IsTestHost(string? exePath = null)
    {
        string checkPath = exePath ?? AdminManager.GetExecutablePath();
        return checkPath.Contains("MicMute.Tests", StringComparison.OrdinalIgnoreCase) ||
               checkPath.Contains("testhost", StringComparison.OrdinalIgnoreCase);
    }

    public static bool CreateScheduledTask(string exePath)
    {
        if (IsTestHost(exePath) || IsTestHost()) return true;
        try
        {
            using var com = new ComScope();
            object folder = com.ConnectToRootFolder(out object scheduler);
            object definition = BuildTaskDefinition(com, scheduler, exePath);
            com.Call(folder, "RegisterTaskDefinition", TaskName, definition, RegisterCreateOrUpdate, null, null, LogonInteractiveToken, null);
            return true;
        }
        catch (UnauthorizedAccessException) { return false; } // expected without administrator rights
        catch (Exception ex)
        {
            DiagnosticLogger.LogError("CreateScheduledTask failed", ex);
            return false;
        }
    }

    private static object BuildTaskDefinition(ComScope com, object scheduler, string exePath)
    {
        string user = WindowsIdentity.GetCurrent().Name;
        object definition = com.Call(scheduler, "NewTask", 0)!;
        ComScope.Set(com.Get(definition, "RegistrationInfo")!, "Description", "MicMute Startup Task");

        object principal = com.Get(definition, "Principal")!;
        ComScope.Set(principal, "UserId", user);
        ComScope.Set(principal, "LogonType", LogonInteractiveToken);
        ComScope.Set(principal, "RunLevel", RunLevelHighest);

        object settings = com.Get(definition, "Settings")!;
        ComScope.Set(settings, "ExecutionTimeLimit", NoTimeLimit);
        ComScope.Set(settings, "DisallowStartIfOnBatteries", false);
        ComScope.Set(settings, "StopIfGoingOnBatteries", false);
        ComScope.Set(settings, "Priority", NormalPriority);

        object trigger = com.Call(com.Get(definition, "Triggers")!, "Create", TriggerLogon)!;
        ComScope.Set(trigger, "UserId", user);
        ComScope.Set(trigger, "Enabled", true);

        object action = com.Call(com.Get(definition, "Actions")!, "Create", ActionExecute)!;
        ComScope.Set(action, "Path", exePath);
        return definition;
    }

    /// <summary>Builds the task and lets Windows validate it without registering anything. For tests.</summary>
    internal static string BuildAndValidateTaskXml(string exePath)
    {
        using var com = new ComScope();
        object folder = com.ConnectToRootFolder(out object scheduler);
        object definition = BuildTaskDefinition(com, scheduler, exePath);
        com.Call(folder, "RegisterTaskDefinition", TaskName + ".Validation", definition, RegisterValidateOnly, null, null, LogonInteractiveToken, null);
        return (string)com.Get(definition, "XmlText")!;
    }

    public static bool RemoveScheduledTask()
    {
        if (IsTestHost()) return true;
        try
        {
            using var com = new ComScope();
            com.Call(com.ConnectToRootFolder(out _), "DeleteTask", TaskName, 0);
            return true;
        }
        catch (Exception ex) when (IsNotFound(ex)) { return true; }
        catch (Exception ex)
        {
            DiagnosticLogger.LogError("RemoveScheduledTask failed", ex);
            return false;
        }
    }

    public static bool IsScheduledTaskConfigured() => IsScheduledTaskMatching(null);

    /// <summary>
    /// With no path: whether the task exists. With a path: whether it also starts that exe with the settings
    /// MicMute needs, so tasks created by older versions are replaced.
    /// </summary>
    private static bool IsScheduledTaskMatching(string? expectedExePath)
    {
        try
        {
            using var com = new ComScope();
            object? task = com.Call(com.ConnectToRootFolder(out _), "GetTask", TaskName);
            if (task == null) return false;
            if (expectedExePath == null) return true;

            if (com.Get(task, "Enabled") is not true) return false;
            object definition = com.Get(task, "Definition")!;
            if (com.Get(com.Get(definition, "Principal")!, "RunLevel") is not RunLevelHighest) return false;

            object settings = com.Get(definition, "Settings")!;
            if (com.Get(settings, "ExecutionTimeLimit") as string != NoTimeLimit
                || com.Get(settings, "DisallowStartIfOnBatteries") is not false
                || com.Get(settings, "StopIfGoingOnBatteries") is not false
                || com.Get(settings, "Priority") is not NormalPriority) return false;

            object actions = com.Get(definition, "Actions")!;
            if (com.Get(actions, "Count") is not int count || count < 1) return false;
            string? configuredPath = com.Get(com.Get(actions, "Item", 1)!, "Path") as string; // 1-based COM collection
            return string.Equals(configuredPath?.Trim().Trim('"'), expectedExePath.Trim().Trim('"'), StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (IsNotFound(ex)) { return false; }
        catch (Exception ex)
        {
            DiagnosticLogger.LogError("Reading the startup task failed", ex);
            return false;
        }
    }

    private static bool IsNotFound(Exception ex) => ex is FileNotFoundException || (uint)ex.HResult == 0x80070002;

    /// <summary>
    /// Calls Task Scheduler through plain COM automation and releases every object it handed out. C#'s
    /// <c>dynamic</c> would do the same but loads the whole runtime compiler into the app's memory.
    /// </summary>
    private sealed class ComScope : IDisposable
    {
        private readonly System.Collections.Generic.List<object> _objects = new();

        public object ConnectToRootFolder(out object scheduler)
        {
            Type type = Type.GetTypeFromProgID("Schedule.Service") ?? throw new InvalidOperationException("Task Scheduler is not available.");
            scheduler = Track(Activator.CreateInstance(type))!;
            Call(scheduler, "Connect");
            return Call(scheduler, "GetFolder", "\\")!;
        }

        public object? Get(object target, string name, params object?[] index) => Track(Invoke(target, name, BindingFlags.GetProperty, index));
        public object? Call(object target, string name, params object?[] args) => Track(Invoke(target, name, BindingFlags.InvokeMethod, args));
        public static void Set(object target, string name, object value) => Invoke(target, name, BindingFlags.SetProperty, value);

        private static object? Invoke(object target, string name, BindingFlags kind, params object?[] args)
        {
            try { return target.GetType().InvokeMember(name, kind, null, target, args, System.Globalization.CultureInfo.InvariantCulture); }
            catch (TargetInvocationException ex) when (ex.InnerException != null)
            {
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
                throw;
            }
        }

        private object? Track(object? value)
        {
            if (value != null && Marshal.IsComObject(value)) _objects.Add(value);
            return value;
        }

        public void Dispose()
        {
            for (int i = _objects.Count - 1; i >= 0; i--)
            {
                try { Marshal.ReleaseComObject(_objects[i]); } catch { }
            }
            _objects.Clear();
        }
    }
}
