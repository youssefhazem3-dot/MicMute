using System;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Windows.Input;

namespace MicMute;

/// <summary>Compile-time JSON writer, so saving never builds a reflection-based serializer in memory.</summary>
[JsonSerializable(typeof(AppSettings))]
internal sealed partial class SettingsJsonContext : JsonSerializerContext
{
}

/// <summary>JSON compatibility boundary for persisted application settings.</summary>
public static class SettingsCodec
{
    private static readonly JsonDocumentOptions DocumentOptions = new()
    {
        AllowTrailingCommas = true,
        CommentHandling = JsonCommentHandling.Skip
    };

    public static string Serialize(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return JsonSerializer.Serialize(Normalize(settings), SettingsJsonContext.Default.AppSettings);
    }

    /// <summary>Tells MicMute's settings apart from another program's settings.json, even when damaged.</summary>
    internal static bool LooksLikeMicMuteSettings(string? text) =>
        text != null
        && (text.Contains("\"SelectedDeviceId\"", StringComparison.OrdinalIgnoreCase)
            || text.Contains("\"HotkeyModifiers\"", StringComparison.OrdinalIgnoreCase)
            || text.Contains("\"OsdDuration\"", StringComparison.OrdinalIgnoreCase));

    /// <summary>Reads settings, falling back to defaults for unusable text.</summary>
    public static AppSettings Deserialize(string json) =>
        TryDeserialize(json, out AppSettings? settings) ? settings! : new AppSettings();

    public static bool TryDeserialize(string? json, out AppSettings? settings)
    {
        settings = null;
        if (string.IsNullOrWhiteSpace(json)) return false;

        try
        {
            // Very old versions could write a duration that is not valid JSON.
            if (json.Contains("NaN", StringComparison.Ordinal) || json.Contains("Infinity", StringComparison.Ordinal))
                json = Regex.Replace(json, "(\"OsdDuration\"\\s*:\\s*)(NaN|Infinity|-Infinity)(?=\\s*[,}])", "$1\"$2\"", RegexOptions.CultureInvariant);
            using JsonDocument document = JsonDocument.Parse(json, DocumentOptions);
            if (document.RootElement.ValueKind != JsonValueKind.Object) return false;

            JsonElement root = document.RootElement;
            AppSettings defaults = new();
            // v1.0.10 and v1.0.11 stored a copy of the Windows volume here and marked it as not customized.
            // Windows already applies its own volume, so that copy made the chime quieter twice.
            int soundVolume = GetBoolean(root, "SoundVolumeCustomized", fallback: true)
                ? GetInt(root, "SoundVolume", defaults.SoundVolume)
                : defaults.SoundVolume;
            settings = Normalize(new AppSettings
            {
                SelectedDeviceId = GetString(root, "SelectedDeviceId", defaults.SelectedDeviceId),
                Hotkey = GetEnum(root, "Hotkey", defaults.Hotkey),
                HotkeyModifiers = GetEnum(root, "HotkeyModifiers", defaults.HotkeyModifiers),
                RunOnStartup = GetBoolean(root, "RunOnStartup", defaults.RunOnStartup),
                StartMinimized = GetBoolean(root, "StartMinimized", defaults.StartMinimized),
                EnableOsd = GetBoolean(root, "EnableOsd", defaults.EnableOsd),
                OsdDuration = GetDouble(root, "OsdDuration", defaults.OsdDuration),
                OsdPosition = GetString(root, "OsdPosition", defaults.OsdPosition),
                LightMode = GetBoolean(root, "LightMode", defaults.LightMode),
                RunAsAdmin = GetBoolean(root, "RunAsAdmin", defaults.RunAsAdmin),
                WarnWhenBlocked = GetBoolean(root, "WarnWhenBlocked", defaults.WarnWhenBlocked),
                PlaySoundFeedback = GetBoolean(root, "PlaySoundFeedback", defaults.PlaySoundFeedback),
                SoundVolume = soundVolume,
                HoldKeyMode = GetBoolean(root, "HoldKeyMode", defaults.HoldKeyMode),
                SyncAllMicrophones = GetBoolean(root, "SyncAllMicrophones", defaults.SyncAllMicrophones),
                LockMuteState = GetBoolean(root, "LockMuteState", defaults.LockMuteState),
                StartupMuteMode = GetInt(root, "StartupMuteMode", defaults.StartupMuteMode)
            });
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    public static AppSettings Normalize(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        double duration = settings.OsdDuration;
        duration = !double.IsFinite(duration) ? 1.5 : Math.Clamp(duration, 0.1, 30.0);
        int volume = Math.Clamp(settings.SoundVolume, 0, 100);
        int startupMuteMode = settings.StartupMuteMode is >= 0 and <= 2 ? settings.StartupMuteMode : 0;
        string osdPosition = NormalizeOsdPosition(settings.OsdPosition);
        return settings with
        {
            SelectedDeviceId = RepairEndpointId(settings.SelectedDeviceId ?? string.Empty),
            Hotkey = Enum.IsDefined(settings.Hotkey)
                && settings.Hotkey is not (Key.System or Key.ImeProcessed or Key.DeadCharProcessed)
                && KeyInterop.VirtualKeyFromKey(settings.Hotkey) is > 0 and < 255
                ? settings.Hotkey : Key.F1,
            HotkeyModifiers = ((int)settings.HotkeyModifiers & ~15) == 0 ? settings.HotkeyModifiers : ModifierKeys.None,
            OsdDuration = duration,
            OsdPosition = osdPosition,
            SoundVolume = volume,
            StartupMuteMode = startupMuteMode
        };
    }

    /// <summary>Canonicalizes OSD screen placement to Center, Bottom, or Top.</summary>
    public static string NormalizeOsdPosition(string? osdPosition)
    {
        return osdPosition?.Trim() switch
        {
            string s when string.Equals(s, "Bottom", StringComparison.OrdinalIgnoreCase) => "Bottom",
            string s when string.Equals(s, "Top", StringComparison.OrdinalIgnoreCase) => "Top",
            _ => "Center"
        };
    }

    private static string RepairEndpointId(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return string.Empty;

        const string prefix = "0.0.1.";
        bool isEndpoint = (value.StartsWith(prefix, StringComparison.Ordinal) || value.StartsWith("{" + prefix, StringComparison.Ordinal)) &&
                          value.Contains("}.{", StringComparison.Ordinal);
        if (!isEndpoint) return value;
        if (!value.StartsWith("{", StringComparison.Ordinal)) value = "{" + value;
        return value.EndsWith("}", StringComparison.Ordinal) ? value : value + "}";
    }

    private static bool GetBoolean(JsonElement root, string property, bool fallback)
    {
        if (!TryGetProperty(root, property, out JsonElement value)) return fallback;
        return value.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.String when bool.TryParse(value.GetString(), out bool parsed) => parsed,
            _ => fallback
        };
    }

    private static string GetString(JsonElement root, string property, string fallback) =>
        TryGetProperty(root, property, out JsonElement value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : fallback;

    private static double GetDouble(JsonElement root, string property, double fallback)
    {
        if (!TryGetProperty(root, property, out JsonElement value)) return fallback;
        if (value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out double number)) return number;
        return value.ValueKind == JsonValueKind.String &&
               double.TryParse(value.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed)
            ? parsed
            : fallback;
    }

    private static int GetInt(JsonElement root, string property, int fallback)
    {
        if (!TryGetProperty(root, property, out JsonElement value)) return fallback;
        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int number)) return number;
        return value.ValueKind == JsonValueKind.String &&
               int.TryParse(value.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed)
            ? parsed
            : fallback;
    }

    private static TEnum GetEnum<TEnum>(JsonElement root, string property, TEnum fallback)
        where TEnum : struct, Enum
    {
        if (!TryGetProperty(root, property, out JsonElement value)) return fallback;
        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int number))
            return (TEnum)Enum.ToObject(typeof(TEnum), number);
        return value.ValueKind == JsonValueKind.String && Enum.TryParse(value.GetString(), true, out TEnum parsed)
            ? parsed
            : fallback;
    }

    private static bool TryGetProperty(JsonElement root, string name, out JsonElement value)
    {
        foreach (JsonProperty property in root.EnumerateObject())
        {
            if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                value = property.Value;
                return true;
            }
        }

        value = default;
        return false;
    }
}
