using System.Diagnostics;
using Microsoft.Win32;

namespace UsageBubbles;

/// <summary>
/// The plugin's "Start with Windows" entry. Windows keeps it in the current user's Run list, next to UsageBubbles' own.
/// The plugin starts at sign-in and waits for rustyfiles' Dock; when the Dock is not running it costs one idle window.
/// </summary>
static class Startup
{
    public const string Name = "RustyFilesUsageBubbles";
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";

    static string Command => $"\"{Environment.ProcessPath}\"";

    public static bool IsOn
    {
        get
        {
            using var run = Registry.CurrentUser.OpenSubKey(RunKey);
            if (run?.GetValue(Name) == null) return false;
            using var approved = Registry.CurrentUser.OpenSubKey(ApprovedKey);
            return approved?.GetValue(Name) is not byte[] { Length: > 0 } state || state[0] % 2 == 0;
        }
    }

    public static void Set(bool on)
    {
        if (on == IsOn) return;
        try
        {
            using var run = Registry.CurrentUser.CreateSubKey(RunKey);
            if (on) run.SetValue(Name, Command);
            else run.DeleteValue(Name, false);
            using var approved = Registry.CurrentUser.OpenSubKey(ApprovedKey, true);
            approved?.DeleteValue(Name, false);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
    }

    /// <summary>Corrects the startup entry after the .exe was moved or updated.</summary>
    public static void FollowMove()
    {
        try
        {
            using var run = Registry.CurrentUser.OpenSubKey(RunKey, true);
            if (run?.GetValue(Name) is string old && old != Command) run.SetValue(Name, Command);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
    }

    /// <summary>Finds UsageBubbles.exe for the "Open UsageBubbles" button, or null when it is not beside this app or on PATH.</summary>
    public static string? FindUsageBubbles(PluginConfig config)
    {
        if (config.UsageBubblesExe is { Length: > 0 } own && File.Exists(own)) return own;
        var here = Path.GetDirectoryName(Environment.ProcessPath);
        var candidates = new List<string>();
        if (here != null) candidates.Add(Path.Combine(here, "UsageBubbles.exe"));
        foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            if (Path.IsPathFullyQualified(dir)) candidates.Add(Path.Combine(dir, "UsageBubbles.exe"));
        candidates.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "UsageBubbles", "UsageBubbles.exe"));
        candidates.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".usage-bubbles", "UsageBubbles.exe"));
        if (candidates.FirstOrDefault(File.Exists) is { } found) return found;
        // Running copies are often started from a download or scratch folder: ask the process itself.
        try
        {
            foreach (var p in Process.GetProcessesByName("UsageBubbles"))
            {
                try
                {
                    if (p.MainModule?.FileName is { } file && File.Exists(file)) return file;
                }
                catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or UnauthorizedAccessException) { }
                finally { p.Dispose(); }
            }
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        return null;
    }

    public static void OpenUsageBubbles(PluginConfig config)
    {
        if (FindUsageBubbles(config) is not { } exe) return;
        try
        {
            Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true })?.Dispose();
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { }
    }
}
