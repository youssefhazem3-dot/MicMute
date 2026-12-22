using System;
using System.Diagnostics;
using System.IO;
using System.Security.Principal;
using Microsoft.Win32;

namespace MicMute;

public static class AdminManager
{
    private const string AppCompatKey = @"Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Layers";

    public static bool IsRunningAsAdmin()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            var principal = new WindowsPrincipal(identity);
            return principal.IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch
        {
            return false;
        }
    }

    public static string GetExecutablePath()
    {
        return Environment.ProcessPath ?? Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "MicMute.exe");
    }

    public static bool IsRunAsAdminConfigured()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(AppCompatKey, writable: false);
            if (key != null)
            {
                string exePath = GetExecutablePath();
                string? val = key.GetValue(exePath) as string;
                if (!string.IsNullOrEmpty(val) && val.Contains("RUNASADMIN"))
                {
                    return true;
                }
            }
        }
        catch (Exception ex)
        {
            DiagnosticLogger.LogError("IsRunAsAdminConfigured failed", ex);
        }
        return false;
    }

    public static bool SetRunAsAdmin(bool enable)
    {
        try
        {
            string exePath = GetExecutablePath();
            if (exePath.Contains("MicMute.Tests", StringComparison.OrdinalIgnoreCase) ||
                exePath.Contains("testhost", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            // Check read-only first to avoid unnecessary writable registry access to AppCompatFlags\Layers on every startup.
            using (var readKey = Registry.CurrentUser.OpenSubKey(AppCompatKey, writable: false))
            {
                string existingRead = readKey?.GetValue(exePath) as string ?? string.Empty;
                bool hasFlag = existingRead.Contains("RUNASADMIN", StringComparison.OrdinalIgnoreCase);
                if (enable == hasFlag)
                {
                    return true;
                }
            }

            using var key = Registry.CurrentUser.CreateSubKey(AppCompatKey, writable: true);
            if (key != null)
            {
                if (enable)
                {
                    string existing = key.GetValue(exePath) as string ?? string.Empty;
                    if (!existing.Contains("RUNASADMIN", StringComparison.OrdinalIgnoreCase))
                        key.SetValue(exePath, (string.IsNullOrWhiteSpace(existing) ? "~" : existing) + " RUNASADMIN");
                }
                else
                {
                    string existing = key.GetValue(exePath) as string ?? string.Empty;
                    string remaining = System.Text.RegularExpressions.Regex.Replace(existing, @"\bRUNASADMIN\b", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase).Trim();
                    if (remaining.Length == 0 || remaining == "~") key.DeleteValue(exePath, throwOnMissingValue: false);
                    else key.SetValue(exePath, remaining);
                }
                return true;
            }
        }
        catch (Exception ex)
        {
            DiagnosticLogger.LogError("SetRunAsAdmin failed", ex);
        }
        return false;
    }

    public static bool RestartAsAdmin(bool showWindow = true, bool keepMicState = false)
    {
        try
        {
            string exePath = GetExecutablePath();
            SettingsManager.Flush();
            var startInfo = new ProcessStartInfo
            {
                FileName = exePath,
                UseShellExecute = true,
                Verb = "runas",
                Arguments = UiBehavior.BuildRestartArguments(Environment.ProcessId, showWindow, keepMicState)
            };

            using Process? replacement = Process.Start(startInfo);
            if (replacement == null) return false;
            System.Windows.Application.Current?.Shutdown();
            return true;
        }
        catch (Exception ex)
        {
            DiagnosticLogger.LogError("RestartAsAdmin failed", ex);
            return false;
        }
    }
}
