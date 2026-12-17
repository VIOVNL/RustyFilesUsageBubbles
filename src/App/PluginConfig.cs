using System.Text.Json;
using System.Text.Json.Serialization;

namespace UsageBubbles;

/// <summary>
/// Preferences that belong to the RustyFiles plugin only, kept apart from UsageBubbles' own settings.json so the two programs can
/// share the same account, colour and update settings without fighting over one file.
/// </summary>
sealed class PluginConfig
{
    /// <summary>Accounts this plugin leaves off its island, as "<see cref="Key"/>". They stay in UsageBubbles itself.</summary>
    public HashSet<string> HiddenAccounts { get; set; } = [];

    /// <summary>Optional: where UsageBubbles.exe lives, for the "Open UsageBubbles" button. Empty means "look for it".</summary>
    public string UsageBubblesExe { get; set; } = "";

    /// <summary>
    /// Island background material: empty follows RustyFiles (its backdrop when "One bar follows the app's theme" is on, otherwise the
    /// Dock's glass), or "mica", "micaalt", "acrylic", "glass" or "solid" to force one from the plugin's settings panel.
    /// </summary>
    public string MaterialOverride { get; set; } = "";

    public static string Home { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RustyFilesUsageBubbles");

    static string FilePath => Path.Combine(Home, "plugin.json");

    public static PluginConfig Load()
    {
        try
        {
            return JsonSerializer.Deserialize(File.ReadAllBytes(FilePath), PluginConfigJson.Default.PluginConfig) ?? new();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return new();
        }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Home);
            string tmp = FilePath + ".tmp";
            File.WriteAllBytes(tmp, JsonSerializer.SerializeToUtf8Bytes(this, PluginConfigJson.Default.PluginConfig));
            File.Move(tmp, FilePath, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    public bool IsHidden(TrackerConfig t) => HiddenAccounts.Contains(Key(t));

    public void SetHidden(TrackerConfig t, bool hidden)
    {
        if (hidden) HiddenAccounts.Add(Key(t));
        else HiddenAccounts.Remove(Key(t));
    }

    /// <summary>Stable name for an account, the same one UsageBubbles shows: provider, folder and display name.</summary>
    public static string Key(TrackerConfig t) => $"{t.Provider}|{t.Folder ?? ""}|{t.Name}";
}

[JsonSourceGenerationOptions(WriteIndented = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(PluginConfig))]
partial class PluginConfigJson : JsonSerializerContext;
