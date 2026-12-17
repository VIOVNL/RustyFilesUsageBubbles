using System.Text.Json.Serialization;
using System.Text.Json;

namespace UsageBubbles;

/// <summary>Whose usage a tracker shows.</summary>
enum Provider { Claude, Codex, OpenCode }

/// <summary>The theme picked in the settings.</summary>
enum ThemeChoice { MatchWindows, Dark, Light }

/// <summary>One circle on the desktop. Folder is where the provider's program keeps the account; null means the normal place.</summary>
sealed class TrackerConfig
{
    public Provider Provider { get; set; }
    public string? Folder { get; set; }

    /// <summary>The name shown in the circle.</summary>
    public string Name { get; set; } = "";

    /// <summary>Where the circle is on the screen, in pixels.</summary>
    public int X { get; set; }
    public int Y { get; set; }

    /// <summary>The diameter at 100% scaling.</summary>
    public int Size { get; set; } = 72;

    /// <summary>Trackers with the same number move together; 0 means on its own.</summary>
    public int Group { get; set; }

    /// <summary>The name with the provider in front, unless it is the same.</summary>
    [JsonIgnore] public string FullName => Name == Provider.ToString() ? Name : $"{Provider}, {Name}";
}

/// <summary>Everything the user can change, kept in settings.json in the user's own folder.</summary>
sealed class Settings
{
    public const int DefaultOrange = 30, DefaultRed = 70;

    /// <summary>Shows the 5-hour limit as a second bubble inside the circle.</summary>
    public bool ShowFiveHour { get; set; } = true;

    /// <summary>Puts the 5-hour limit in the big circle and the weekly limit in the small bubble inside it.</summary>
    public bool SwapLimits { get; set; }

    /// <summary>Seconds between two checks for new usage.</summary>
    public int UpdateSeconds { get; set; } = 5;
    public ThemeChoice Theme { get; set; }

    /// <summary>The percentages from which a bubble turns orange and red.</summary>
    public int OrangeFrom { get; set; } = DefaultOrange;
    public int RedFrom { get; set; } = DefaultRed;

    /// <summary>Own colours as 0xRRGGBB. Null uses the theme's colour.</summary>
    public uint? Green { get; set; }
    public uint? Orange { get; set; }
    public uint? Red { get; set; }

    public List<TrackerConfig> Trackers { get; set; } = [];

    /// <summary>The app's folder for settings and for accounts added through its menu.</summary>
    public static string Home { get; } = Environment.GetEnvironmentVariable("USAGE_BUBBLES_HOME")
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".usage-bubbles");

    static string FilePath => Path.Combine(Home, "settings.json");

    /// <summary>Reads the settings. A file that cannot be understood is put aside and the app starts fresh.</summary>
    public static Settings Load()
    {
        Settings? s = null;
        try { s = JsonSerializer.Deserialize(File.ReadAllBytes(FilePath), SettingsJson.Default.Settings); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        catch (JsonException)
        {
            try { File.Move(FilePath, FilePath + ".broken", true); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        s ??= new();
        s.Fix();
        return s;
    }

    /// <summary>Brings values that were edited by hand, or don't fit together, back within their limits.</summary>
    public void Fix()
    {
        Trackers ??= []; // "null" in the file
        Trackers.RemoveAll(t => t == null);
        UpdateSeconds = Math.Clamp(UpdateSeconds, 1, 3600);
        OrangeFrom = Math.Clamp(OrangeFrom, 1, 99);
        RedFrom = Math.Clamp(RedFrom, OrangeFrom + 1, 100);
        foreach (var t in Trackers)
        {
            t.Name ??= "";
            t.Size = Math.Clamp(t.Size, 24, 180);
        }
    }

    /// <summary>Puts the colours and their percentages back to how they came.</summary>
    public void ResetColours()
    {
        (OrangeFrom, RedFrom) = (DefaultOrange, DefaultRed);
        (Green, Orange, Red) = (null, null, null);
    }

    /// <summary>Writes the settings through a temporary file, so a crash can never leave half a file.</summary>
    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Home);
            string tmp = FilePath + ".tmp";
            File.WriteAllBytes(tmp, JsonSerializer.SerializeToUtf8Bytes(this, SettingsJson.Default.Settings));
            File.Move(tmp, FilePath, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}

/// <summary>Reading and writing of the settings file, generated at build time.</summary>
[JsonSourceGenerationOptions(WriteIndented = true, UseStringEnumConverter = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(Settings))]
partial class SettingsJson : JsonSerializerContext;
