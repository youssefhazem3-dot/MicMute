using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;

namespace MicMute;

/// <summary>Thread-safe settings cache and isolated persistence implementation.</summary>
public sealed class SettingsStore : IDisposable
{
    internal const string SettingsFileName = "settings.json";
    /// <summary>The version before the last save; used when settings.json is damaged or unreadable.</summary>
    internal const string BackupFileName = "settings.json.bak";
    /// <summary>A copy of a settings file that could not be used, kept so nothing is ever lost.</summary>
    internal const string RescuedFileName = "settings.unreadable.json";

    private const int SaveDelayMilliseconds = 200;
    private const int ReadAttempts = 10;
    private const int ReadRetryMilliseconds = 50;

    private readonly object _sync = new();
    private readonly string _defaultFolder;
    private readonly string _appDirectory;
    private readonly string _locationPointerFile;
    private readonly Timer _saveTimer;
    private volatile AppSettings? _cachedSettings; // never modified, only replaced
    private PendingSave? _pendingSave;
    private Exception? _lastSaveFailure;
    private string? _loadWarning;
    private bool _rescueBeforeSave;
    private volatile bool _disposed;
    private string? _activeFolder;

    public SettingsStore(string defaultAppDataFolder, string appDirectory)
    {
        if (string.IsNullOrWhiteSpace(defaultAppDataFolder)) throw new ArgumentException("A default settings directory is required.", nameof(defaultAppDataFolder));
        if (string.IsNullOrWhiteSpace(appDirectory)) throw new ArgumentException("An application directory is required.", nameof(appDirectory));
        _defaultFolder = Path.GetFullPath(defaultAppDataFolder);
        _appDirectory = Path.GetFullPath(appDirectory);
        _locationPointerFile = Path.Combine(_defaultFolder, "location.txt");
        _saveTimer = new Timer(OnSaveTimer, null, Timeout.Infinite, Timeout.Infinite);
    }

    public event EventHandler<string>? SaveFailed;

    /// <summary>Tells the user once when the settings could not be loaded normally; otherwise null.</summary>
    public string? TakeLoadWarning()
    {
        lock (_sync)
        {
            string? warning = _loadWarning;
            _loadWarning = null;
            return warning;
        }
    }

    public string GetDataFolderPath()
    {
        lock (_sync) return GetDataFolderPathNoLock();
    }

    public string GetSettingsFilePath()
    {
        lock (_sync) return GetSettingsFilePathNoLock();
    }

    /// <summary>The current settings. Never waits for a save in progress, so a key press can ask for them at any time.</summary>
    public AppSettings Load()
    {
        if (!_disposed && _cachedSettings is { } cached) return cached;
        lock (_sync)
        {
            ThrowIfDisposed();
            return LoadNoLock();
        }
    }

    public void Save(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        lock (_sync)
        {
            ThrowIfDisposed();
            LoadNoLock(); // never replace a file that has not been looked at yet
            AppSettings normalized = SettingsCodec.Normalize(settings);
            string settingsFile = GetSettingsFilePathNoLock();
            if (_cachedSettings == normalized && _pendingSave is null && _lastSaveFailure is null && File.Exists(settingsFile))
            {
                return;
            }
            _cachedSettings = normalized;
            _pendingSave = new PendingSave(settingsFile, normalized);
            _lastSaveFailure = null;
            _saveTimer.Change(SaveDelayMilliseconds, Timeout.Infinite);
        }
    }

    public void Flush()
    {
        Exception? failure;
        string? message;
        lock (_sync)
        {
            ThrowIfDisposed();
            _saveTimer.Change(Timeout.Infinite, Timeout.Infinite);
            failure = PersistPendingNoLock(out message);
        }
        RaiseSaveFailure(message);
        if (failure is not null) throw failure;
    }

    public void SetCustomDataFolder(string newPath)
    {
        string destination = string.IsNullOrWhiteSpace(newPath) ? _defaultFolder : Path.GetFullPath(newPath);
        string? failureMessage = null;
        Exception? persistFailure = null;
        try
        {
            lock (_sync)
            {
                ThrowIfDisposed();
                _saveTimer.Change(Timeout.Infinite, Timeout.Infinite);
                persistFailure = PersistPendingNoLock(out failureMessage);
                if (persistFailure is null)
                {
                    MoveSettingsNoLock(destination, LoadNoLock(), writeLocationPointer: !PathsEqual(destination, _defaultFolder));
                }
            }
        }
        finally
        {
            RaiseSaveFailure(failureMessage);
        }
        if (persistFailure is not null) throw persistFailure;
    }

    public void ResetAllSettings()
    {
        lock (_sync)
        {
            ThrowIfDisposed();
            string settingsFile = GetSettingsFilePathNoLock();
            AppSettings defaults = new();
            try
            {
                WriteSettingsFileNoLock(settingsFile, defaults);
                _pendingSave = null;
                _lastSaveFailure = null;
                _saveTimer.Change(Timeout.Infinite, Timeout.Infinite);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                Exception failure = ToIOException("Could not reset settings.", ex);
                _lastSaveFailure = failure;
                _pendingSave = new PendingSave(settingsFile, defaults);
                _saveTimer.Change(SaveDelayMilliseconds, Timeout.Infinite);
            }
            _cachedSettings = defaults;
        }
    }

    public void OpenDataFolderInExplorer()
    {
        string folder = GetDataFolderPath();
        Directory.CreateDirectory(folder);
        using Process? process = Process.Start(new ProcessStartInfo { FileName = folder, UseShellExecute = true });
    }

    public void Dispose()
    {
        lock (_sync)
        {
            if (_disposed) return;
            _disposed = true;
            _saveTimer.Dispose();
        }
    }

    private AppSettings LoadNoLock()
    {
        if (_cachedSettings is not null) return _cachedSettings;
        string path = GetSettingsFilePathNoLock();
        FileState state = TryReadSettings(path, ReadAttempts, out AppSettings? settings);
        if (state == FileState.Valid) return _cachedSettings = settings!;
        if (state == FileState.Missing) return _cachedSettings = new AppSettings(); // first start, or deleted on purpose

        // An unusable file must never be silently replaced: keep a copy before the next save.
        _rescueBeforeSave = true;
        if (TryReadSettings(BackupPathFor(path), 1, out AppSettings? backup) == FileState.Valid)
        {
            _loadWarning = "Your settings file could not be read, so the previous version was restored.";
            DiagnosticLogger.LogError($"Settings file was {state}; restored from the backup.");
            if (state == FileState.Damaged) // a locked file may still hold newer settings; leave it alone
            {
                _pendingSave = new PendingSave(path, backup!);
                _saveTimer.Change(SaveDelayMilliseconds, Timeout.Infinite);
            }
            return _cachedSettings = backup!;
        }

        _loadWarning = $"Could not read your settings, so defaults are in use. Your old file is kept as {RescuedFileName}.";
        DiagnosticLogger.LogError($"Settings file was {state} and there was no usable backup.");
        return _cachedSettings = new AppSettings();
    }

    /// <summary>Reads one settings file, waiting briefly for a program that has it locked (antivirus, backup).</summary>
    private static FileState TryReadSettings(string path, int attempts, out AppSettings? settings)
    {
        settings = null;
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                if (!File.Exists(path)) return FileState.Missing;
                string json = File.ReadAllText(path);
                return SettingsCodec.LooksLikeMicMuteSettings(json) && SettingsCodec.TryDeserialize(json, out settings)
                    ? FileState.Valid : FileState.Damaged;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (attempt >= attempts) return FileState.Locked;
                Thread.Sleep(ReadRetryMilliseconds);
            }
        }
    }

    private void MoveSettingsNoLock(string destinationFolder, AppSettings settings, bool writeLocationPointer)
    {
        string destinationSettings = Path.Combine(destinationFolder, SettingsFileName);
        string sourceSettings = Path.Combine(_appDirectory, SettingsFileName);
        string portableFlag = Path.Combine(_appDirectory, "portable.flag");
        if (File.Exists(destinationSettings) && !IsMicMuteSettingsFile(destinationSettings))
        {
            throw new IOException("That folder already has another program's settings.json. Choose a different folder.");
        }
        bool removeSource = !PathsEqual(destinationSettings, sourceSettings) && IsMicMuteSettingsFile(sourceSettings);
        FileSnapshot destinationBefore = FileSnapshot.Capture(destinationSettings);
        FileSnapshot sourceBefore = removeSource ? FileSnapshot.Capture(sourceSettings) : new FileSnapshot(false, null);
        FileSnapshot pointerBefore = FileSnapshot.Capture(_locationPointerFile);
        bool flagBefore = File.Exists(portableFlag);

        try
        {
            AtomicWrite(destinationSettings, SettingsCodec.Serialize(settings));
            if (writeLocationPointer) AtomicWrite(_locationPointerFile, destinationFolder);
            else if (File.Exists(_locationPointerFile)) File.Delete(_locationPointerFile);

            if (flagBefore) File.Delete(portableFlag);
            if (removeSource)
            {
                File.Delete(sourceSettings);
                File.Delete(BackupPathFor(sourceSettings));
            }

            _cachedSettings = settings;
            _activeFolder = destinationFolder;
            _pendingSave = null;
            _lastSaveFailure = null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            RestoreSnapshot(destinationSettings, destinationBefore);
            if (removeSource) RestoreSnapshot(sourceSettings, sourceBefore);
            RestoreSnapshot(_locationPointerFile, pointerBefore);
            RestorePortableFlag(portableFlag, flagBefore);
            throw ToIOException("Could not change the settings storage location.", exception);
        }
    }

    private string GetDataFolderPathNoLock()
    {
        if (_activeFolder is not null) return _activeFolder;
        // Portable mode: the flag file, or settings that MicMute itself wrote next to the exe. A settings.json
        // that belongs to another program in the same folder must be left alone.
        bool portable = File.Exists(Path.Combine(_appDirectory, "portable.flag"))
            || IsMicMuteSettingsFile(Path.Combine(_appDirectory, SettingsFileName));
        _activeFolder = portable ? _appDirectory : GetConfiguredCustomFolderNoLock() ?? _defaultFolder;
        return _activeFolder;
    }

    private static bool IsMicMuteSettingsFile(string path)
    {
        try { return File.Exists(path) && SettingsCodec.LooksLikeMicMuteSettings(File.ReadAllText(path)); }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }

    private string? GetConfiguredCustomFolderNoLock()
    {
        try
        {
            if (!File.Exists(_locationPointerFile)) return null;
            string configured = File.ReadAllText(_locationPointerFile).Trim();
            if (string.IsNullOrWhiteSpace(configured)) return null;
            if (Directory.Exists(configured)) return Path.GetFullPath(configured);
            _loadWarning = $"Your settings folder is not available ({configured}), so the default folder is in use.";
            return null;
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    private string GetSettingsFilePathNoLock() => Path.Combine(GetDataFolderPathNoLock(), SettingsFileName);

    private static string BackupPathFor(string settingsFile) => settingsFile + ".bak";

    private Exception? PersistPendingNoLock(out string? message)
    {
        message = null;
        if (_pendingSave is null) return _lastSaveFailure;
        PendingSave pending = _pendingSave;
        try
        {
            WriteSettingsFileNoLock(pending.FilePath, pending.Settings);
            _pendingSave = null;
            _lastSaveFailure = null;
            return null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            Exception failure = ToIOException("Could not save settings.", exception);
            _lastSaveFailure = failure;
            message = failure.Message;
            return failure;
        }
    }

    private void WriteSettingsFileNoLock(string path, AppSettings settings)
    {
        if (_rescueBeforeSave)
        {
            // Fails the save, and so keeps the original, if the copy cannot be made.
            if (File.Exists(path)) File.Copy(path, Path.Combine(Path.GetDirectoryName(path)!, RescuedFileName), overwrite: true);
            AtomicWrite(path, SettingsCodec.Serialize(settings)); // do not turn the bad file into the backup
            _rescueBeforeSave = false;
            return;
        }
        AtomicWrite(path, SettingsCodec.Serialize(settings), BackupPathFor(path));
    }

    private void OnSaveTimer(object? _)
    {
        string? message;
        lock (_sync)
        {
            if (_disposed) return;
            PersistPendingNoLock(out message);
        }
        RaiseSaveFailure(message);
    }

    private void RaiseSaveFailure(string? message)
    {
        if (message is not null) SaveFailed?.Invoke(this, message);
    }

    private static readonly Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    /// <summary>
    /// Writes a complete temporary file and swaps it in. With <paramref name="backupPath"/>, the old file is
    /// renamed to become the backup, so keeping one costs no extra disk writes.
    /// </summary>
    private static void AtomicWrite(string path, string contents, string? backupPath = null)
    {
        string? directory = Path.GetDirectoryName(path);
        if (string.IsNullOrWhiteSpace(directory)) throw new IOException("The settings file has no parent directory.");
        Directory.CreateDirectory(directory);
        string temporary = Path.Combine(directory, "." + Path.GetFileName(path) + "." + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(Utf8NoBom.GetBytes(contents));
                stream.Flush(flushToDisk: true); // a power cut must not leave an empty file behind
            }
            const int maxRetries = 3;
            for (int attempt = 0; attempt < maxRetries; attempt++)
            {
                try
                {
                    if (backupPath != null && File.Exists(path) && TryReplaceKeepingBackup(temporary, path, backupPath)) break;
                    File.Move(temporary, path, overwrite: true);
                    break;
                }
                catch (Exception ex) when ((ex is IOException or UnauthorizedAccessException) && attempt < maxRetries - 1)
                {
                    Thread.Sleep(30);
                }
            }
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }

    private static bool TryReplaceKeepingBackup(string temporary, string path, string backupPath)
    {
        try
        {
            File.Replace(temporary, path, backupPath, ignoreMetadataErrors: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            // Some drives cannot swap files. The settings matter more than the backup. Fall back only
            // while the new contents still exist.
            if (!File.Exists(temporary)) throw;
            return false;
        }
    }

    private static void RestoreSnapshot(string path, FileSnapshot snapshot)
    {
        try
        {
            if (snapshot.Exists) AtomicWrite(path, snapshot.Contents!);
            else if (File.Exists(path)) File.Delete(path);
        }
        catch (Exception ex)
        {
            DiagnosticLogger.LogError($"RestoreSnapshot failed for '{path}'", ex);
        }
    }

    private static void RestorePortableFlag(string path, bool shouldExist)
    {
        try
        {
            if (shouldExist && !File.Exists(path))
            {
                string? directory = Path.GetDirectoryName(path);
                if (!string.IsNullOrWhiteSpace(directory)) Directory.CreateDirectory(directory);
                File.WriteAllText(path, "1", Utf8NoBom);
            }
            else if (!shouldExist && File.Exists(path)) File.Delete(path);
        }
        catch (Exception ex)
        {
            DiagnosticLogger.LogError($"RestorePortableFlag failed for '{path}'", ex);
        }
    }

    private static IOException ToIOException(string message, Exception exception) =>
        exception as IOException ?? new IOException(message, exception);

    private static bool PathsEqual(string first, string second) => string.Equals(
        Path.GetFullPath(first).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
        Path.GetFullPath(second).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
        StringComparison.OrdinalIgnoreCase);

    private void ThrowIfDisposed()
    {
        if (_disposed) throw new ObjectDisposedException(nameof(SettingsStore));
    }

    private enum FileState { Valid, Missing, Damaged, Locked }

    private sealed record PendingSave(string FilePath, AppSettings Settings);
    private sealed record FileSnapshot(bool Exists, string? Contents)
    {
        public static FileSnapshot Capture(string path) => File.Exists(path)
            ? new FileSnapshot(true, File.ReadAllText(path))
            : new FileSnapshot(false, null);
    }
}
