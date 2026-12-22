using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace MicMute.Tests;

internal static class UpdaterCases
{
    public static void Run(Action<string, Action> test)
    {
        test("fix 5: only a package with a matching checksum is accepted", OnlyVerifiedPackages);
        test("fix 4: a rejected or discarded download leaves nothing in Temp", LeavesNothingBehind);
        test("fix 4: restarts keep the microphone state", RestartsKeepMicState);
        test("low: a failed replacement never loses the working program", ReplacementNeverLosesOriginal);
        test("fix 4: programs are started with the desktop user's rights and arguments", StartsAsDesktopUser);
    }

    private sealed class FakeGitHub : HttpMessageHandler
    {
        public byte[] Zip = Array.Empty<byte>();
        public Func<HttpResponseMessage> Sums = () => new HttpResponseMessage(HttpStatusCode.NotFound);
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) =>
            Task.FromResult(request.RequestUri!.AbsolutePath.EndsWith(".zip", StringComparison.Ordinal)
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Zip) } : Sums());
    }

    private static byte[] Package()
    {
        byte[] exe = new byte[70000];
        exe[0] = (byte)'M'; exe[1] = (byte)'Z';
        var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        using (var entry = zip.CreateEntry("MicMute.exe").Open()) entry.Write(exe);
        return stream.ToArray();
    }

    private static UpdateInfo Info(string version, string? sumsUrl) => new(new Version(1, 0, 0), Version.Parse(version), "v" + version,
        "MicMute-win-x64.zip", "https://example.invalid/MicMute-win-x64.zip", sumsUrl, 1000, "https://example.invalid/");

    private static HttpResponseMessage Text(string text) => new(HttpStatusCode.OK) { Content = new StringContent(text) };
    private static string[] Stages(string version) => Directory.GetDirectories(Path.GetTempPath(), $"MicMute-Update-{version}-*");

    /// <summary>Waits on another thread: earlier UI tests leave a message loop on this one, which would wait for itself.</summary>
    private static string Download(UpdateInfo update, HttpClient http) =>
        Task.Run(() => UpdateManager.DownloadAndStageUpdateAsync(update, null, http)).GetAwaiter().GetResult();

    private static void OnlyVerifiedPackages()
    {
        const string version = "99.1.0";
        var github = new FakeGitHub { Zip = Package() };
        using var http = new HttpClient(github);
        string Try(string? sums) => Download(Info(version, sums), http);
        const string url = "https://example.invalid/SHA256SUMS.txt";

        Check.Throws<InvalidDataException>(() => Try(null));
        Check.Throws<InvalidDataException>(() => Try(url)); // 404
        github.Sums = () => Text("garbage");
        Check.Throws<InvalidDataException>(() => Try(url));
        github.Sums = () => Text(new string('a', 64) + "  MicMute-win-x64.zip");
        Check.Throws<InvalidDataException>(() => Try(url));

        string hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(github.Zip));
        github.Sums = () => Text(hash + "  MicMute-win-x64.zip");
        string staged = Try(url);
        Check.True(File.Exists(staged), "a verified package must be accepted");
        UpdateManager.DiscardStagedUpdate(staged);
    }

    private static void LeavesNothingBehind()
    {
        const string version = "99.2.0";
        foreach (string leftover in Stages(version)) Directory.Delete(leftover, recursive: true); // from an interrupted test run
        var github = new FakeGitHub { Zip = Package() };
        using var http = new HttpClient(github);
        Check.Throws<InvalidDataException>(() => Download(Info(version, "https://example.invalid/s"), http));
        Check.Equal(0, Stages(version).Length, "a rejected download must be deleted");

        github.Sums = () => Text(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(github.Zip)) + "  MicMute-win-x64.zip");
        string staged = Download(Info(version, "https://example.invalid/s"), http);
        Check.Equal(1, Stages(version).Length);
        UpdateManager.DiscardStagedUpdate(staged); // what happens after a declined UAC prompt
        Check.Equal(0, Stages(version).Length, "a declined update must be deleted");

        string mine = Path.Combine(Path.GetTempPath(), "not-micmute-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(mine);
        UpdateManager.DiscardStagedUpdate(Path.Combine(mine, "MicMute.exe"));
        Check.True(Directory.Exists(mine), "only the updater's own folders may be deleted");
        Directory.Delete(mine);

        string old = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "MicMute-Update-99.3.0-old")).FullName;
        string recent = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "MicMute-Update-99.3.0-new")).FullName;
        Directory.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddDays(-2));
        UpdateManager.DeleteAbandonedStages();
        Check.True(!Directory.Exists(old) && Directory.Exists(recent), "only abandoned downloads are cleaned up");
        Directory.Delete(recent);
    }

    private static void RestartsKeepMicState()
    {
        Check.True(UpdateManager.BuildRelaunchArguments(false, "", replaced: true, "1.0.0").Contains("--keep-mic-state"));
        string failed = UpdateManager.BuildRelaunchArguments(true, "", replaced: false, "1.0.0");
        Check.True(failed.Contains("--keep-mic-state") && failed.Contains("--update-failed") && !failed.Contains("--updated-from"), failed);
        Check.True(UiBehavior.BuildRestartArguments(5, true, keepMicState: true).Contains("--keep-mic-state"));
        Check.True(!UiBehavior.BuildRestartArguments(5, true).Contains("--keep-mic-state"), "a normal start still applies the startup state");
    }

    private static void ReplacementNeverLosesOriginal()
    {
        string dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "MicMute-ReplaceTest-" + Guid.NewGuid().ToString("N"))).FullName;
        try
        {
            string staged = Path.Combine(dir, "staged.bin"), target = Path.Combine(dir, "MicMute.bin"), backup = target + ".update.bak";
            File.WriteAllText(staged, "new");

            // Copying fails on every attempt because the staged file is locked.
            File.WriteAllText(target, "original");
            using (new FileStream(staged, FileMode.Open, FileAccess.Read, FileShare.None))
                Check.True(!UpdateManager.ReplaceExecutableWithRetry(staged, target, 3, 1));
            Check.Equal("original", File.ReadAllText(target), "the original must be back in place");

            // An earlier interrupted update left only the backup.
            File.Move(target, backup);
            using (new FileStream(staged, FileMode.Open, FileAccess.Read, FileShare.None))
                Check.True(!UpdateManager.ReplaceExecutableWithRetry(staged, target, 3, 1));
            Check.Equal("original", File.ReadAllText(target), "the backup must be restored, not deleted");

            Check.True(UpdateManager.ReplaceExecutableWithRetry(staged, target, 3, 1));
            Check.Equal("new", File.ReadAllText(target));
            Check.True(!File.Exists(backup));
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    private static void StartsAsDesktopUser()
    {
        string output = Path.Combine(Path.GetTempPath(), "micmute-args-" + Guid.NewGuid().ToString("N") + ".txt");
        try
        {
            Check.True(ShellLauncher.TryStartAsDesktopUser(Environment.ProcessPath!, BuildEcho(output)), "Explorer must accept the request");
            Check.True(SpinWait.SpinUntil(() => File.Exists(output) && new FileInfo(output).Length > 0, 10000), "the program did not start");
            Thread.Sleep(100);
            string[] lines = File.ReadAllLines(output);
            Check.Equal("--minimized|with space", lines[0]);
            // Normally false, but on GitHub's build machines the desktop itself runs as administrator.
            Check.Equal("elevated=" + DesktopIsElevated(), lines[1], "it must have the desktop's rights, not ours");
        }
        finally { File.Delete(output); }
    }

    private static bool DesktopIsElevated()
    {
        GetWindowThreadProcessId(GetShellWindow(), out int desktop);
        using var process = System.Diagnostics.Process.GetProcessById(desktop);
        Check.True(OpenProcessToken(process.Handle, 0x0008 /* TOKEN_QUERY */, out IntPtr token), "the desktop's rights could not be read");
        try
        {
            Check.True(GetTokenInformation(token, 20 /* TokenElevation */, out int elevated, sizeof(int), out _));
            return elevated != 0;
        }
        finally { CloseHandle(token); }
    }

    [DllImport("user32.dll")] private static extern IntPtr GetShellWindow();
    [DllImport("user32.dll")] private static extern int GetWindowThreadProcessId(IntPtr window, out int processId);
    [DllImport("advapi32.dll", SetLastError = true)] private static extern bool OpenProcessToken(IntPtr process, int access, out IntPtr token);
    [DllImport("advapi32.dll", SetLastError = true)] private static extern bool GetTokenInformation(IntPtr token, int kind, out int value, int size, out int needed);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);

    private static string BuildEcho(string output)
    {
        // Under "dotnet MicMute.Tests.dll" the process is dotnet itself, so pass the test assembly along.
        bool isHost = Path.GetFileName(Environment.ProcessPath!).Equals("dotnet.exe", StringComparison.OrdinalIgnoreCase);
        return (isHost ? $"\"{typeof(UpdaterCases).Assembly.Location}\" " : "") + $"--echo-args \"{output}\" --minimized \"with space\"";
    }
}
