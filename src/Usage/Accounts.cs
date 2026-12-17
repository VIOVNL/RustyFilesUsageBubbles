using System.Diagnostics;

namespace UsageBubbles;

/// <summary>Where accounts live on this PC, and how to start the programs that belong to them.</summary>
static class Accounts
{
    static readonly string Profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    /// <summary>The folder a provider's program uses by itself.</summary>
    public static string Normal(Provider p) => p switch
    {
        Provider.Claude => Path.Combine(Profile, ".claude"),
        Provider.Codex => Path.Combine(Profile, ".codex"),
        _ => Environment.GetEnvironmentVariable("XDG_DATA_HOME") is { Length: > 0 } d ? d : Path.Combine(Profile, ".local", "share")
    };

    /// <summary>The file in an account's folder that shows the account has been used. OpenCode makes its own before anyone signs in.</summary>
    static string SignInName(Provider p) => p switch
    {
        Provider.Claude => ".credentials.json",
        Provider.Codex => "auth.json",
        _ => @"opencode\opencode.db"
    };

    /// <summary>
    /// The folders that hold a sign-in: the normal one, shown as null, its neighbours such as ".claude-work"
    /// and the ones made by this app.
    /// </summary>
    public static List<string?> Folders(Provider p)
    {
        List<string?> list = [];
        if (SignedIn(Normal(p))) list.Add(null);
        try
        {
            if (p != Provider.OpenCode)
            {
                foreach (var d in Directory.EnumerateDirectories(Profile, Path.GetFileName(Normal(p)) + "-*"))
                {
                    if (SignedIn(d)) list.Add(d);
                    else list.AddRange(Directory.EnumerateDirectories(d).Where(SignedIn));
                }
            }
            if (Directory.Exists(Settings.Home))
                list.AddRange(Directory.EnumerateDirectories(Settings.Home, p.ToString().ToLowerInvariant() + "-*").Where(SignedIn));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return list;

        bool SignedIn(string folder) => File.Exists(Path.Combine(folder, SignInName(p)));
    }

    /// <summary>Makes an empty folder for another account.</summary>
    public static string NewFolder(Provider p)
    {
        for (int n = 2; ; n++)
        {
            string d = Path.Combine(Settings.Home, $"{p.ToString().ToLowerInvariant()}-{n}");
            if (Directory.Exists(d)) continue;
            Directory.CreateDirectory(d);
            return d;
        }
    }

    /// <summary>Finds the Claude Code, Codex or OpenCode program. Returns null when it isn't installed.</summary>
    public static string? Program(Provider p)
    {
        string name = p.ToString().ToLowerInvariant();
        string package = p switch
        {
            Provider.Claude => @"node_modules\@anthropic-ai\claude-code",
            Provider.Codex => @"node_modules\@openai\codex",
            _ => @"node_modules\@opencode\cli"
        };
        var folders = (Environment.GetEnvironmentVariable("PATH") ?? "")
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Append(Path.Combine(Profile, ".local", "bin"))
            .Append(Path.Combine(Profile, ".opencode", "bin"))
            .Append(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "npm"))
            .Where(Path.IsPathFullyQualified); // a relative one would depend on where the app was started

        foreach (var d in folders)
        {
            string exe = Path.Combine(d, name + ".exe"), inner = Path.Combine(d, package);
            if (File.Exists(exe)) return exe;
            // npm installs a script; the real program sits in its package
            if (!File.Exists(Path.Combine(d, name + ".cmd")) || !Directory.Exists(inner)) continue;
            try
            {
                if (Directory.EnumerateFiles(inner, name + ".exe", SearchOption.AllDirectories).FirstOrDefault() is { } found) return found;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        return null;
    }

    /// <summary>Points a program at one account, and drops variables that would make it use a different one.</summary>
    public static void Prepare(ProcessStartInfo info, Provider p, string? folder)
    {
        foreach (var k in info.Environment.Keys.Where(Foreign).ToArray()) info.Environment.Remove(k);
        if (folder != null)
        {
            info.Environment[p switch { Provider.Claude => "CLAUDE_CONFIG_DIR", Provider.Codex => "CODEX_HOME", _ => "XDG_DATA_HOME" }] = folder;
            if (p == Provider.OpenCode) info.Environment.Remove("OPENCODE_DB"); // it would point back at the normal account
        }
        info.Environment["DISABLE_AUTOUPDATER"] = info.Environment["OPENCODE_DISABLE_AUTOUPDATE"] = "1";

        static bool Foreign(string k)
        {
            const StringComparison any = StringComparison.OrdinalIgnoreCase;
            return k.StartsWith("CLAUDE", any) || k.StartsWith("ANTHROPIC_", any) || k.Equals("CODEX_HOME", any) || k.Equals("OPENAI_API_KEY", any)
                || k.Equals("OPENCODE_API_KEY", any);
        }
    }

    /// <summary>Opens the provider's own sign-in in a console window. Returns false when its program isn't installed.</summary>
    public static bool SignIn(Provider p, string? folder)
    {
        if (Program(p) is not { } exe) return false;
        // the full path, so that a cmd.exe lying next to the app is never started instead
        string cmd = Path.Combine(Environment.SystemDirectory, "cmd.exe"), command = p switch
        {
            Provider.Claude => "auth login",
            Provider.Codex => "login",
            // the OpenCode that may be running only knows the normal account, so another one is signed in without it
            _ => "auth login opencode --method device" + (folder != null ? " --standalone" : "")
        };
        var info = new ProcessStartInfo(cmd, $"/s /c \"\"{exe}\" {command} & pause\"") { UseShellExecute = false, WorkingDirectory = Profile };
        Prepare(info, p, folder);
        Process.Start(info)?.Dispose();
        return true;
    }
}
