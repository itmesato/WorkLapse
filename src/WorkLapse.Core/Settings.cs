using System.Text.Json;
using System.Text.Json.Serialization;

namespace WorkLapse.Core;

public enum ScreenMode { FollowMe, MainWindow, EveryWindow }

public sealed class AppEntry
{
    public string Name { get; set; } = "";
    public string Group { get; set; } = "Other";
    /// <summary>File names, not paths. "*" is allowed, for names that include a version number.</summary>
    public string[] Exes { get; set; } = [];
    public bool Enabled { get; set; } = true;
    public bool RecordWhileIdle { get; set; }
}

public sealed class Settings
{
    public string CapturesFolder { get; set; } = AppPaths.DefaultCaptures;
    public double IntervalSeconds { get; set; } = 10;
    public ScreenMode Screen { get; set; } = ScreenMode.FollowMe;
    public bool Sounds { get; set; } = true;
    /// <summary>Ask GitHub for a newer version when the window opens. Only the Viewer goes online.</summary>
    public bool CheckForUpdates { get; set; } = true;
    public double IdleMinutes { get; set; } = 2;
    public double SessionBreakMinutes { get; set; } = 15;
    public int DayEndHour { get; set; } = 4;
    public int JpegQuality { get; set; } = 92;
    /// <summary>Taller screens are scaled down to this height. 0 keeps the full resolution.</summary>
    public int MaxHeight { get; set; }
    public bool SkipUnchanged { get; set; } = true;
    public string Hotkey { get; set; } = "Ctrl+Alt+P";
    /// <summary>"wgc" (graphics card) or "gdi" (plain desktop copy). Only in the file, not in the Settings page.</summary>
    public string CaptureMethod { get; set; } = "wgc";
    public List<AppEntry> Apps { get; set; } = [];

    [JsonIgnore] public TimeSpan SessionBreak => TimeSpan.FromMinutes(SessionBreakMinutes);
    [JsonIgnore] public TimeSpan IdleLimit => TimeSpan.FromMinutes(IdleMinutes);

    public static bool Exists => File.Exists(AppPaths.SettingsFile);

    /// <summary>A missing or damaged file gives defaults. A damaged one is kept beside it for rescue.</summary>
    public static Settings Load()
    {
        Settings? s = null;
        for (int attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                if (File.Exists(AppPaths.SettingsFile)) s = FromJson(File.ReadAllText(AppPaths.SettingsFile));
                break;
            }
            catch (JsonException)
            {
                try { File.Copy(AppPaths.SettingsFile, AppPaths.SettingsFile + ".damaged", true); } catch (IOException) { }
                break;
            }
            catch (IOException) { Thread.Sleep(50); } // being replaced by the other program
        }
        return (s ?? new Settings()).Repaired();
    }

    public void Save()
    {
        Directory.CreateDirectory(AppPaths.Data);
        string temp = AppPaths.SettingsFile + ".tmp";
        File.WriteAllText(temp, ToJson());
        File.Move(temp, AppPaths.SettingsFile, true);
    }

    public string ToJson() => JsonSerializer.Serialize(this, SettingsJson.Default.Settings);
    public static Settings? FromJson(string json) => JsonSerializer.Deserialize(json, SettingsJson.Default.Settings);

    /// <summary>Puts out-of-range values back in range and adds presets the file doesn't have.</summary>
    public Settings Repaired()
    {
        if (string.IsNullOrWhiteSpace(CapturesFolder) || !Path.IsPathFullyQualified(CapturesFolder)) CapturesFolder = AppPaths.DefaultCaptures;
        IntervalSeconds = Clamp(IntervalSeconds, 1, 3600, 10);
        IdleMinutes = Clamp(IdleMinutes, 0.25, 240, 2);
        SessionBreakMinutes = Clamp(SessionBreakMinutes, 1, 720, 15);
        DayEndHour = Math.Clamp(DayEndHour, 0, 12);
        JpegQuality = Math.Clamp(JpegQuality, 40, 100);
        MaxHeight = MaxHeight <= 0 ? 0 : Math.Clamp(MaxHeight, 480, 4320);
        if (!Enum.IsDefined(Screen)) Screen = ScreenMode.FollowMe;
        if (CaptureMethod is not ("wgc" or "gdi")) CaptureMethod = "wgc";
        if (Core.Hotkey.Parse(Hotkey) is null) Hotkey = "Ctrl+Alt+P";
        Apps = [.. (Apps ?? []).Where(a => a is { Name.Length: > 0, Exes.Length: > 0 })];
        foreach (AppEntry preset in AppPresets.Create())
            if (!Apps.Any(a => a.Name.Equals(preset.Name, StringComparison.OrdinalIgnoreCase))) Apps.Add(preset);
        return this;

        static double Clamp(double v, double min, double max, double fallback) => double.IsFinite(v) ? Math.Clamp(v, min, max) : fallback;
    }

    /// <summary>The app an .exe belongs to, or null.</summary>
    public AppEntry? Match(string exeName) => Apps.FirstOrDefault(a => a.Enabled && AppPresets.IsMatch(a, exeName));
}

[JsonSourceGenerationOptions(WriteIndented = true, PropertyNameCaseInsensitive = true, UseStringEnumConverter = true, AllowTrailingCommas = true, ReadCommentHandling = JsonCommentHandling.Skip)]
[JsonSerializable(typeof(Settings))]
sealed partial class SettingsJson : JsonSerializerContext;

public static class AppPaths
{
    static bool IsCustom => Environment.GetEnvironmentVariable("WORKLAPSE_DATA") is { Length: > 0 };

    /// <summary>Settings and exports. Outside Documents, where Windows' ransomware protection can block new programs.</summary>
    public static string Data { get; } = Environment.GetEnvironmentVariable("WORKLAPSE_DATA") is { Length: > 0 } custom
        ? Path.GetFullPath(custom)
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "WorkLapse");

    public static string SettingsFile => Path.Combine(Data, "settings.json");
    public static string MonitorsFile => Path.Combine(Data, "monitors.txt");
    /// <summary>Pictures\Worklapse, or inside the data folder when that is custom.</summary>
    public static string DefaultCaptures => IsCustom ? Path.Combine(Data, "Captures") : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Worklapse");
    public static string Exports => Path.Combine(Data, "Exports");

    /// <summary>A name for mutexes and window classes. A custom data folder gets its own, so tests don't meet the real app.</summary>
    public static string InstanceName(string name)
    {
        if (!IsCustom) return name;
        uint hash = 2166136261;
        foreach (char c in Data.ToLowerInvariant()) hash = (hash ^ c) * 16777619;
        return $"{name}.{hash:x8}";
    }
}

/// <summary>Messages from the Viewer to the Recorder's hidden window.</summary>
public static class RecorderMessages
{
    public static string WindowClass => AppPaths.InstanceName("WorkLapse.Recorder");
    public const uint SettingsChanged = 0x8000 + 10, OpenViewer = 0x8000 + 11, TogglePause = 0x8000 + 13, Quit = 0x8000 + 14;
    /// <summary>Returns 1 + state, plus (1 + index of the app in front) * 256.</summary>
    public const uint Status = 0x8000 + 12;
}
