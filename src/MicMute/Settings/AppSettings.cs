using System.Windows.Input;

namespace MicMute;

public sealed record AppSettings
{
    public string SelectedDeviceId { get; init; } = string.Empty;

    public Key Hotkey { get; init; } = Key.F1;

    public ModifierKeys HotkeyModifiers { get; init; } = ModifierKeys.None;

    public bool RunOnStartup { get; init; }

    public bool StartMinimized { get; init; }

    public bool EnableOsd { get; init; } = true;

    public double OsdDuration { get; init; } = 1.5;

    public string OsdPosition { get; init; } = "Center";

    public bool LightMode { get; init; }

    public bool RunAsAdmin { get; init; }

    /// <summary>Tell the user once per start when an administrator window hides the shortcut from MicMute.</summary>
    public bool WarnWhenBlocked { get; init; } = true;

    public bool PlaySoundFeedback { get; init; }
    /// <summary>Percentage of the current Windows volume; 100 plays as loud as everything else.</summary>
    public int SoundVolume { get; init; } = 100;

    public bool HoldKeyMode { get; init; }
    public bool SyncAllMicrophones { get; init; }
    public bool LockMuteState { get; init; }
    public int StartupMuteMode { get; init; }
}