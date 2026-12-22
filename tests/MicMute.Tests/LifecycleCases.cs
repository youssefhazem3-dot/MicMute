using System;
using System.Linq;

namespace MicMute.Tests;

internal static class LifecycleCases
{
    public static void Run(Action<string, Action> test)
    {
        test(nameof(OccupiedInstanceDoesNotTakeOwnershipOrTerminateOwner), OccupiedInstanceDoesNotTakeOwnershipOrTerminateOwner);
        test(nameof(TaskbarCreatedMessageIsRegistered), TaskbarCreatedMessageIsRegistered);
        test("fix 10: an instance this process may not open counts as running", InaccessibleInstanceCountsAsRunning);
        test("fix 7: the startup task has no time limit, ignores battery and runs at normal priority", StartupTaskSettings);
        test("fix 13: errors are written to a capped log, without repeats", ErrorsAreLogged);
        test("fix 13: a few errors are survived, a flood is not", ErrorBudgetIsLimited);
    }

    private static void InaccessibleInstanceCountsAsRunning()
    {
        string name = "Local\\MicMuteTests_" + Guid.NewGuid().ToString("N");
        var security = new System.Security.AccessControl.MutexSecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        security.AddAccessRule(new System.Security.AccessControl.MutexAccessRule(
            new System.Security.Principal.SecurityIdentifier(System.Security.Principal.WellKnownSidType.LocalSystemSid, null),
            System.Security.AccessControl.MutexRights.FullControl, System.Security.AccessControl.AccessControlType.Allow));
        using var other = System.Threading.MutexAcl.Create(false, name, out _, security);
        using var mine = AppInstanceMutex.TryAcquire(name);
        Check.True(mine == null, "must report a running instance instead of crashing");
    }

    private static void StartupTaskSettings()
    {
        var xml = System.Xml.Linq.XDocument.Parse(StartupManager.BuildAndValidateTaskXml(@"C:\Program Files\MicMute\MicMute.exe"));
        string? Value(string element) => xml.Descendants().FirstOrDefault(e => e.Name.LocalName == element)?.Value;
        Check.Equal("PT0S", Value("ExecutionTimeLimit"), "the 72 hour default would stop MicMute");
        Check.Equal("false", Value("DisallowStartIfOnBatteries"));
        Check.Equal("false", Value("StopIfGoingOnBatteries"));
        Check.Equal("5", Value("Priority"));
        Check.Equal("HighestAvailable", Value("RunLevel"));
        Check.Equal(@"C:\Program Files\MicMute\MicMute.exe", Value("Command"));
        Check.True(!string.IsNullOrEmpty(xml.Descendants().First(e => e.Name.LocalName == "LogonTrigger").Elements().FirstOrDefault(e => e.Name.LocalName == "UserId")?.Value),
            "it must start for this user only");
    }

    private static void ErrorsAreLogged()
    {
        string path = System.IO.Path.Combine(SettingsManager.GetDataFolderPath(), DiagnosticLogger.ErrorFileName);
        string unique = "test error " + Guid.NewGuid().ToString("N");
        DiagnosticLogger.LogError(unique, new InvalidOperationException("the reason"));
        DiagnosticLogger.LogError(unique, new InvalidOperationException("the reason"));
        string log = System.IO.File.ReadAllText(path);
        Check.True(log.Contains("the reason"), "the cause must be in the log");
        Check.Equal(2, log.Split(unique).Length, "a repeated error is written once");

        System.IO.File.WriteAllText(path, new string('x', 200 * 1024));
        DiagnosticLogger.LogError("after the cap " + unique);
        Check.True(new System.IO.FileInfo(path).Length < 10 * 1024, "the log must not grow without limit");
    }

    private static void ErrorBudgetIsLimited()
    {
        var budget = new ErrorBudget(maximum: 3, TimeSpan.FromSeconds(60));
        for (int i = 0; i < 3; i++) Check.True(budget.TrySpend(1000 + i));
        Check.True(!budget.TrySpend(1010), "a flood must stop the app");
        Check.True(budget.TrySpend(61_000), "old errors are forgiven");
    }

    private static void TaskbarCreatedMessageIsRegistered()
    {
        Check.True(MainWindow.WM_TASKBARCREATED > 0, "WM_TASKBARCREATED must be registered with Windows");
        Check.True(MainWindow.WM_TASKBARCREATED != MainWindow.WM_SHOWME, "WM_TASKBARCREATED must be unique from WM_SHOWME");
    }

    private static void OccupiedInstanceDoesNotTakeOwnershipOrTerminateOwner()
    {
        string name = "Local\\MicMuteTests_" + Guid.NewGuid().ToString("N");
        using var first = AppInstanceMutex.TryAcquire(name);
        Check.True(first != null, "first instance must acquire the mutex");

        using var occupied = AppInstanceMutex.TryAcquire(name);
        Check.True(occupied == null, "second instance must report the occupied mutex");
        Check.True(first!.IsOwned, "the first instance must retain ownership");

        first.Dispose();
        using var replacement = AppInstanceMutex.TryAcquire(name);
        Check.True(replacement != null, "a new instance must acquire after the owner exits");
    }
}
