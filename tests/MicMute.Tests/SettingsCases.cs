using System;
using System.IO;
using System.Threading;
using System.Windows.Input;

namespace MicMute.Tests;

public static class SettingsCases
{
    public static void Run(Action<string, Action> test)
    {
        test("loads compact JSON containing commas and escaped quotes", LoadsCompactEscapedJson);
        test("loads multiline JSON containing commas and escaped quotes", LoadsMultilineEscapedJson);
        test("repairs missing braces on a Windows capture endpoint ID", RepairsEndpointBraces);
        test("normalizes nonfinite and out-of-range OSD durations", NormalizesDurations);
        test("save updates memory immediately and flush persists the last coalesced value", SaveFlushesLatestValue);
        test("flush raises and reports persistence failures", FlushReportsPersistenceFailure);
        test("portable to custom migration carries current settings", MigratesPortableSettings);
        test("failed location migration leaves portable data active and intact", FailedMigrationPreservesSource);
        test("reset affects only the current settings file and reloads defaults", ResetLeavesUnrelatedFiles);
        test("portable reset preserves the active directory after restart", PortableResetKeepsDirectory);
        test("flush retries the last value after a transient filesystem failure", FlushRetriesFailure);
        test("invalid hotkey enum values normalize to a usable default", InvalidHotkeyUsesDefault);
        test("WPF sentinel keys normalize to a registerable shortcut", SentinelHotkeysUseDefault);
        test("JSON string text is not rewritten by legacy NaN migration", NamedFloatInStringIsPreserved);
        test("background persistence eventually writes the latest cached value", BackgroundPersistence);
        test("pending saves cannot overwrite migrated or reset settings", PendingSavesRespectTransitions);
        test("sound volume serializes, deserializes, and normalizes within bounds", SoundVolumeSettingsCodecSerializationAndClamping);
        test("power mode settings serialize, deserialize, and normalize within bounds", PowerModeSettingsSerializeDeserializeAndNormalize);
        test("OSD position serializes, deserializes, and normalizes to valid anchors", OsdPositionSettingsSerializeDeserializeAndNormalize);
        test("input: a key press never waits for settings that are being saved", ReadingNeverWaits);
        test("alert: the warning is on until it is switched off, also with older settings files", BlockedAlertSetting);
        test("fix 6: a briefly locked settings file is waited for", LockedFileIsWaitedFor);
        test("fix 6: a file that stays locked is never overwritten by defaults", LockedFileIsPreserved);
        test("fix 6: a damaged settings file is restored from the previous version", DamagedFileIsRestored);
        test("fix 6: a damaged file without a backup is kept for the user", DamagedFileIsKept);
        test("fix 6: deleting settings.json still resets to defaults", DeletedFileMeansDefaults);
        test("fix 6: a missing settings folder is reported", MissingFolderIsReported);
        test("fix 8: another program's settings.json is never changed or deleted", ForeignSettingsAreLeftAlone);
        test("fix 11: a volume copied from Windows by older versions is dropped", CopiedVolumeIsDropped);
    }

    private static AppSettings Mine => new() { SelectedDeviceId = "my-mic", Hotkey = Key.Insert, StartupMuteMode = 1 };

    private static void BlockedAlertSetting()
    {
        Check.True(new AppSettings().WarnWhenBlocked);
        Check.True(SettingsCodec.Deserialize("{\"SelectedDeviceId\":\"\",\"RunAsAdmin\":false}").WarnWhenBlocked, "settings from v1.0.16");
        Check.True(!SettingsCodec.Deserialize(SettingsCodec.Serialize(new AppSettings { WarnWhenBlocked = false })).WarnWhenBlocked, "it must stay off");
    }

    private static void ReadingNeverWaits()
    {
        using var scope = new SettingsScope();
        scope.Store.Save(Mine);
        object busy = typeof(SettingsStore).GetField("_sync", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(scope.Store)!;
        lock (busy) // as while a slow disk is writing
        {
            var reading = System.Threading.Tasks.Task.Run(() => scope.Store.Load());
            Check.True(reading.Wait(2000), "reading must not wait for the save");
            Check.Equal(Mine, reading.Result);
        }
    }

    private static void LockedFileIsWaitedFor()
    {
        using var scope = new SettingsScope();
        scope.WriteSettings(SettingsCodec.Serialize(Mine));
        var locked = new FileStream(scope.SettingsFile, FileMode.Open, FileAccess.Read, FileShare.None);
        using var release = new Timer(_ => locked.Dispose(), null, 150, Timeout.Infinite);
        Check.Equal(Mine, scope.Store.Load());
        Check.True(scope.Store.TakeLoadWarning() == null);
    }

    private static void LockedFileIsPreserved()
    {
        using var scope = new SettingsScope();
        scope.WriteSettings(SettingsCodec.Serialize(Mine));
        using (new FileStream(scope.SettingsFile, FileMode.Open, FileAccess.Read, FileShare.None))
            Check.Equal(Key.F1, scope.Store.Load().Hotkey);
        Check.True(scope.Store.TakeLoadWarning() != null, "the user must be told");
        Check.True(scope.Store.TakeLoadWarning() == null, "once");
        scope.Store.Save(scope.Store.Load() with { LightMode = true });
        scope.Store.Flush();
        string kept = Path.Combine(scope.DefaultDirectory, SettingsStore.RescuedFileName);
        Check.Equal(Mine, SettingsCodec.Deserialize(File.ReadAllText(kept)), "the old settings must still exist");
    }

    private static void DamagedFileIsRestored()
    {
        using var scope = new SettingsScope();
        scope.Store.Save(Mine);
        scope.Store.Flush();
        scope.Store.Save(Mine with { LightMode = true });
        scope.Store.Flush();
        Check.True(File.Exists(Path.Combine(scope.DefaultDirectory, SettingsStore.BackupFileName)), "saving keeps the previous version");
        File.WriteAllText(scope.SettingsFile, "\0\0\0\0\0\0"); // what a power cut can leave behind
        using var reopened = new SettingsStore(scope.DefaultDirectory, scope.AppDirectory);
        Check.Equal(Mine, reopened.Load());
        Check.True(reopened.TakeLoadWarning()!.Contains("restored"));
        reopened.Flush();
        Check.Equal(Mine, SettingsCodec.Deserialize(File.ReadAllText(scope.SettingsFile)), "the repaired file must be written back");
    }

    private static void DamagedFileIsKept()
    {
        using var scope = new SettingsScope();
        const string damaged = "{\"SelectedDeviceId\":\"my-mic\",\"Hotkey\":31,";
        scope.WriteSettings(damaged);
        scope.Store.Save(scope.Store.Load() with { LightMode = true });
        scope.Store.Flush();
        Check.Equal(damaged, File.ReadAllText(Path.Combine(scope.DefaultDirectory, SettingsStore.RescuedFileName)));
        Check.True(SettingsCodec.Deserialize(File.ReadAllText(scope.SettingsFile)).LightMode, "new changes are saved again");
    }

    private static void DeletedFileMeansDefaults()
    {
        using var scope = new SettingsScope();
        scope.Store.Save(Mine); scope.Store.Flush();
        scope.Store.Save(Mine with { LightMode = true }); scope.Store.Flush();
        File.Delete(scope.SettingsFile);
        using var reopened = new SettingsStore(scope.DefaultDirectory, scope.AppDirectory);
        Check.Equal(new AppSettings(), reopened.Load());
        Check.True(reopened.TakeLoadWarning() == null);
    }

    private static void MissingFolderIsReported()
    {
        using var scope = new SettingsScope();
        string custom = Path.Combine(scope.Root, "usb");
        scope.Store.SetCustomDataFolder(custom);
        Directory.Move(custom, custom + "-unplugged");
        using var reopened = new SettingsStore(scope.DefaultDirectory, scope.AppDirectory);
        reopened.Load();
        Check.True(reopened.TakeLoadWarning()!.Contains(custom));
    }

    private static void ForeignSettingsAreLeftAlone()
    {
        const string foreign = "{\"editor.fontSize\":14,\"theme\":\"other app\"}";
        using var scope = new SettingsScope();
        string beside = Path.Combine(scope.AppDirectory, "settings.json");
        File.WriteAllText(beside, foreign);
        Check.Equal(scope.DefaultDirectory, scope.Store.GetDataFolderPath(), "that file does not mean portable mode");
        scope.Store.Save(Mine); scope.Store.Flush();
        scope.Store.SetCustomDataFolder(Path.Combine(scope.Root, "custom"));
        Check.Equal(foreign, File.ReadAllText(beside), "not overwritten by a save, not deleted by a move");

        string occupied = Directory.CreateDirectory(Path.Combine(scope.Root, "occupied")).FullName;
        File.WriteAllText(Path.Combine(occupied, "settings.json"), foreign);
        Check.Throws<IOException>(() => scope.Store.SetCustomDataFolder(occupied));
        Check.Equal(foreign, File.ReadAllText(Path.Combine(occupied, "settings.json")));
        Check.Equal(Mine, scope.Store.Load(), "a refused move changes nothing");
    }

    private static void CopiedVolumeIsDropped()
    {
        Check.Equal(100, SettingsCodec.Deserialize("{\"SoundVolume\":55,\"SoundVolumeCustomized\":false}").SoundVolume);
        Check.Equal(55, SettingsCodec.Deserialize("{\"SoundVolume\":55,\"SoundVolumeCustomized\":true}").SoundVolume);
        Check.Equal(55, SettingsCodec.Deserialize("{\"SoundVolume\":55}").SoundVolume);
    }

    private static void LoadsCompactEscapedJson()
    {
        using var scope = new SettingsScope();
        scope.WriteSettings("{\"SelectedDeviceId\":\"device, \\\"quoted\\\"\\\\path\",\"Hotkey\":\"F9\",\"HotkeyModifiers\":\"Control, Shift\",\"OsdDuration\":2.25}");

        AppSettings settings = scope.Store.Load();

        Check.Equal("device, \"quoted\"\\path", settings.SelectedDeviceId);
        Check.Equal(Key.F9, settings.Hotkey);
        Check.Equal(ModifierKeys.Control | ModifierKeys.Shift, settings.HotkeyModifiers);
        Check.Equal(2.25, settings.OsdDuration);
    }

    private static void InvalidHotkeyUsesDefault()
    {
        AppSettings settings = SettingsCodec.Deserialize("{\"Hotkey\":-999,\"HotkeyModifiers\":999}");
        Check.Equal(Key.F1, settings.Hotkey);
        Check.Equal(ModifierKeys.None, settings.HotkeyModifiers);
    }

    private static void SentinelHotkeysUseDefault()
    {
        foreach (Key key in new[] { Key.System, Key.ImeProcessed, Key.DeadCharProcessed })
        {
            AppSettings settings = SettingsCodec.Normalize(new AppSettings { Hotkey = key });
            Check.Equal(Key.F1, settings.Hotkey, key.ToString());
        }
    }

    private static void BackgroundPersistence()
    {
        using var scope = new SettingsScope();
        for (int i = 0; i < 50; i++) scope.Store.Save(new AppSettings { SelectedDeviceId = "value-" + i });
        Check.True(SpinWait.SpinUntil(() => File.Exists(scope.SettingsFile), 3000), "background save did not run");
        using var reopened = new SettingsStore(scope.DefaultDirectory, scope.AppDirectory);
        Check.Equal("value-49", reopened.Load().SelectedDeviceId);
    }

    private static void PendingSavesRespectTransitions()
    {
        using var scope = new SettingsScope();
        scope.Store.Save(new AppSettings { SelectedDeviceId = "latest-pending" });
        string custom = Path.Combine(scope.Root, "new-location");
        scope.Store.SetCustomDataFolder(custom);
        using (var moved = new SettingsStore(scope.DefaultDirectory, scope.AppDirectory))
            Check.Equal("latest-pending", moved.Load().SelectedDeviceId);
        scope.Store.Save(new AppSettings { SelectedDeviceId = "discard-on-reset" });
        scope.Store.ResetAllSettings();
        scope.Store.Flush();
        using var reset = new SettingsStore(scope.DefaultDirectory, scope.AppDirectory);
        Check.Equal(string.Empty, reset.Load().SelectedDeviceId);
    }

    private static void NamedFloatInStringIsPreserved()
    {
        const string value = "quoted \"OsdDuration\":NaN, still text";
        string json = System.Text.Json.JsonSerializer.Serialize(new AppSettings { SelectedDeviceId = value });
        Check.Equal(value, SettingsCodec.Deserialize(json).SelectedDeviceId);
    }

    private static void LoadsMultilineEscapedJson()
    {
        using var scope = new SettingsScope();
        scope.WriteSettings("""
            {
              "SelectedDeviceId": "C:\\Users\\me, \"Mic\"",
              "OsdPosition": "Top",
              "Hotkey": 94,
              "HotkeyModifiers": 3
            }
            """);

        AppSettings settings = scope.Store.Load();

        Check.Equal("C:\\Users\\me, \"Mic\"", settings.SelectedDeviceId);
        Check.Equal("Top", settings.OsdPosition);
        Check.Equal(Key.F5, settings.Hotkey);
        Check.Equal(ModifierKeys.Alt | ModifierKeys.Control, settings.HotkeyModifiers);
    }

    private static void RepairsEndpointBraces()
    {
        using var scope = new SettingsScope();
        scope.WriteSettings("{\"SelectedDeviceId\":\"0.0.1.00000000}.{7d749311-9f2f-4c5f-aec7-938f4af8ee4c\"}");

        AppSettings settings = scope.Store.Load();

        Check.Equal("{0.0.1.00000000}.{7d749311-9f2f-4c5f-aec7-938f4af8ee4c}", settings.SelectedDeviceId);
    }

    private static void NormalizesDurations()
    {
        using (var nanScope = new SettingsScope())
        {
            nanScope.WriteSettings("{\"OsdDuration\":\"NaN\"}");
            Check.Equal(1.5, nanScope.Store.Load().OsdDuration);
        }

        using (var legacyNanScope = new SettingsScope())
        {
            legacyNanScope.WriteSettings("{\"OsdDuration\":NaN}");
            Check.Equal(1.5, legacyNanScope.Store.Load().OsdDuration);
        }

        using (var infinityScope = new SettingsScope())
        {
            infinityScope.WriteSettings("{\"OsdDuration\":\"Infinity\"}");
            Check.Equal(1.5, infinityScope.Store.Load().OsdDuration);
        }

        using (var lowScope = new SettingsScope())
        {
            lowScope.WriteSettings("{\"OsdDuration\":0.01}");
            Check.Equal(0.1, lowScope.Store.Load().OsdDuration);
        }

        using var highScope = new SettingsScope();
        highScope.WriteSettings("{\"OsdDuration\":99}");
        Check.Equal(30.0, highScope.Store.Load().OsdDuration);
    }

    private static void SaveFlushesLatestValue()
    {
        using var scope = new SettingsScope();
        scope.Store.Save(new AppSettings { SelectedDeviceId = "first" });
        scope.Store.Save(new AppSettings { SelectedDeviceId = "second" });

        Check.Equal("second", scope.Store.Load().SelectedDeviceId, "Save must update the in-memory value immediately.");
        scope.Store.Flush();

        string persisted = File.ReadAllText(scope.SettingsFile);
        Check.True(persisted.Contains("\"second\"", StringComparison.Ordinal), "Flush must atomically persist the final coalesced value.");
    }

    private static void FlushReportsPersistenceFailure()
    {
        using var scope = new SettingsScope(createDefaultDirectory: false);
        File.WriteAllText(scope.DefaultDirectory, "blocks directory creation");
        string failedMessage = string.Empty;
        scope.Store.SaveFailed += (_, message) => failedMessage = message;
        scope.Store.Save(new AppSettings { SelectedDeviceId = "will fail" });

        Check.Throws<IOException>(() => scope.Store.Flush());
        Check.True(!string.IsNullOrWhiteSpace(failedMessage), "SaveFailed should report the failed persistence operation.");
    }

    private static void MigratesPortableSettings()
    {
        using var scope = new SettingsScope();
        File.WriteAllText(Path.Combine(scope.AppDirectory, "portable.flag"), "1");
        scope.WriteSettings("{\"SelectedDeviceId\":\"portable-device\",\"OsdDuration\":2}", scope.AppDirectory);
        string custom = Path.Combine(scope.Root, "custom");

        scope.Store.SetCustomDataFolder(custom);

        Check.Equal(Path.GetFullPath(custom), scope.Store.GetDataFolderPath());
        Check.True(!File.Exists(Path.Combine(scope.AppDirectory, "portable.flag")), "Migration must leave portable mode.");
        using var verifyStore = new SettingsStore(scope.DefaultDirectory, scope.AppDirectory);
        AppSettings reloaded = verifyStore.Load();
        Check.Equal("portable-device", reloaded.SelectedDeviceId);
        Check.Equal(2.0, reloaded.OsdDuration);
    }

    private static void FailedMigrationPreservesSource()
    {
        using var scope = new SettingsScope();
        File.WriteAllText(Path.Combine(scope.AppDirectory, "portable.flag"), "1");
        scope.WriteSettings("{\"SelectedDeviceId\":\"portable-device\"}", scope.AppDirectory);
        string blockedPath = Path.Combine(scope.Root, "blocked-target");
        File.WriteAllText(blockedPath, "not a directory");

        Check.Throws<IOException>(() => scope.Store.SetCustomDataFolder(blockedPath));

        Check.Equal(Path.GetFullPath(scope.AppDirectory), scope.Store.GetDataFolderPath());
        Check.True(File.Exists(Path.Combine(scope.AppDirectory, "portable.flag")));
        Check.True(File.ReadAllText(Path.Combine(scope.AppDirectory, "settings.json")).Contains("portable-device", StringComparison.Ordinal));
    }

    private static void ResetLeavesUnrelatedFiles()
    {
        using var scope = new SettingsScope();
        scope.Store.Save(new AppSettings { SelectedDeviceId = "device" });
        scope.Store.Flush();
        string unrelated = Path.Combine(scope.DefaultDirectory, "keep.txt");
        File.WriteAllText(unrelated, "keep");

        scope.Store.ResetAllSettings();

        Check.True(File.Exists(unrelated), "Reset must not delete files that are not settings.json.");
        Check.True(File.Exists(scope.SettingsFile), "Reset must persist defaults atomically in the current folder.");
        Check.Equal(string.Empty, scope.Store.Load().SelectedDeviceId);
    }

    private static void PortableResetKeepsDirectory()
    {
        using var scope = new SettingsScope();
        scope.WriteSettings("{\"SelectedDeviceId\":\"portable-device\"}", scope.AppDirectory);
        Check.Equal(scope.AppDirectory, scope.Store.GetDataFolderPath());
        scope.Store.ResetAllSettings();
        using var reopened = new SettingsStore(scope.DefaultDirectory, scope.AppDirectory);
        Check.Equal(scope.AppDirectory, reopened.GetDataFolderPath());
        Check.Equal(string.Empty, reopened.Load().SelectedDeviceId);
    }

    private static void FlushRetriesFailure()
    {
        using var scope = new SettingsScope(createDefaultDirectory: false);
        File.WriteAllText(scope.DefaultDirectory, "block");
        scope.Store.Save(new AppSettings { SelectedDeviceId = "retain-this-value" });
        Check.Throws<IOException>(() => scope.Store.Flush());
        File.Delete(scope.DefaultDirectory);
        scope.Store.Flush();
        using var reopened = new SettingsStore(scope.DefaultDirectory, scope.AppDirectory);
        Check.Equal("retain-this-value", reopened.Load().SelectedDeviceId);
    }

    private static void SoundVolumeSettingsCodecSerializationAndClamping()
    {
        Check.Equal(100, new AppSettings().SoundVolume);

        // Normalize clamps out of range
        AppSettings clampedLow = SettingsCodec.Normalize(new AppSettings { SoundVolume = -20 });
        Check.Equal(0, clampedLow.SoundVolume);

        AppSettings clampedHigh = SettingsCodec.Normalize(new AppSettings { SoundVolume = 150 });
        Check.Equal(100, clampedHigh.SoundVolume);

        // Roundtrip
        AppSettings custom = new AppSettings { SoundVolume = 42 };
        Check.Equal(42, SettingsCodec.Deserialize(SettingsCodec.Serialize(custom)).SoundVolume);
    }

    private static void PowerModeSettingsSerializeDeserializeAndNormalize()
    {
        AppSettings custom = new AppSettings
        {
            HoldKeyMode = true,
            SyncAllMicrophones = true,
            LockMuteState = true,
            StartupMuteMode = 2
        };

        string json = SettingsCodec.Serialize(custom);
        AppSettings roundtrip = SettingsCodec.Deserialize(json);
        Check.True(roundtrip.HoldKeyMode, "HoldKeyMode must roundtrip");
        Check.True(roundtrip.SyncAllMicrophones, "SyncAllMicrophones must roundtrip");
        Check.True(roundtrip.LockMuteState, "LockMuteState must roundtrip");
        Check.Equal(2, roundtrip.StartupMuteMode);

        Check.Equal(0, SettingsCodec.Normalize(new AppSettings { StartupMuteMode = -1 }).StartupMuteMode);
        Check.Equal(0, SettingsCodec.Normalize(new AppSettings { StartupMuteMode = 9 }).StartupMuteMode);
        Check.Equal(1, SettingsCodec.Normalize(new AppSettings { StartupMuteMode = 1 }).StartupMuteMode);
    }

    private static void OsdPositionSettingsSerializeDeserializeAndNormalize()
    {
        AppSettings defaults = new();
        Check.Equal("Center", defaults.OsdPosition);

        foreach (string pos in new[] { "Center", "Bottom", "Top" })
        {
            string json = SettingsCodec.Serialize(new AppSettings { OsdPosition = pos });
            AppSettings roundtrip = SettingsCodec.Deserialize(json);
            Check.Equal(pos, roundtrip.OsdPosition);
        }

        Check.Equal("Bottom", SettingsCodec.Deserialize("{\"OsdPosition\":\"  bottom  \"}").OsdPosition);
        Check.Equal("Top", SettingsCodec.Deserialize("{\"OsdPosition\":\"TOP\"}").OsdPosition);
        Check.Equal("Center", SettingsCodec.Normalize(new AppSettings { OsdPosition = "Diagonal" }).OsdPosition);
        Check.Equal("Center", SettingsCodec.Normalize(new AppSettings { OsdPosition = "" }).OsdPosition);
    }

    private sealed class SettingsScope : IDisposable
    {
        public SettingsScope(bool createDefaultDirectory = true)
        {
            Root = Path.Combine(Path.GetTempPath(), "MicMute.SettingsCases", Guid.NewGuid().ToString("N"));
            DefaultDirectory = Path.Combine(Root, "default");
            AppDirectory = Path.Combine(Root, "portable");
            Directory.CreateDirectory(AppDirectory);
            if (createDefaultDirectory)
            {
                Directory.CreateDirectory(DefaultDirectory);
            }

            Store = new SettingsStore(DefaultDirectory, AppDirectory);
        }

        public string Root { get; }
        public string DefaultDirectory { get; }
        public string AppDirectory { get; }
        public SettingsStore Store { get; }
        public string SettingsFile => Path.Combine(DefaultDirectory, "settings.json");

        public void WriteSettings(string json, string? folder = null)
        {
            string targetFolder = folder ?? DefaultDirectory;
            Directory.CreateDirectory(targetFolder);
            File.WriteAllText(Path.Combine(targetFolder, "settings.json"), json);
        }

        public void Dispose()
        {
            try
            {
                Store.Dispose();
                if (Directory.Exists(Root))
                {
                    Directory.Delete(Root, recursive: true);
                }
            }
            catch
            {
            }
        }
    }
}
