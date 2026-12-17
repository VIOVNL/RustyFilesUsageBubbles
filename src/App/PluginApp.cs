using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;
using static UsageBubbles.Native;

namespace UsageBubbles;

/// <summary>The plugin's process: settings, the poller, the Dock watcher and one island per monitor.</summary>
static unsafe class PluginApp
{
    public const uint UsageChanged = WM_APP + 1;
    const nint WatchTimer = 1, AnimTimer = 2, BgTimer = 3;
    const string HostClass = "RustyFilesUsageBubblesHost";
    const int WatchGap = 300, BgGap = 110;
    const int FastGap = 16, RestGap = 66;

    public static Settings Settings = null!;
    public static PluginConfig Config = null!;
    public static RustySettings Rusty = new();
    public static RustyLook Look = RustyLook.None;
    public static List<TrackerRuntime> Trackers = [];
    public static nint Window, Instance;
    public static bool Dark, Demo, HasUsageBubbles;

    static Mutex? _once;
    static readonly Dictionary<string, IslandWindow> Islands = [];
    static List<DockMonitor> _docks = [];
    static List<MonitorInfo2> _monitors = [];
    static string _usagePath = "", _rustyPath = "";
    static string _usageStamp = "", _rustyStamp = "", _trackerSig = "";
    static int _runtimesVersion, _settingsVersion, _visibilityVersion;
    static bool _animOn, _animFast, _screenOff, _ready;
    static TooltipWindow? _tooltip;
    static int _animMs;
    static long _lastTick;

    public static string UsageExe => Startup.FindUsageBubbles(Config) ?? "";

    public static int Run(string[] args)
    {
        _ = SetProcessDpiAwarenessContext(-4); // PER_MONITOR_AWARE_V2; the manifest asks too
        try { SetProcessDPIAware(); } catch { }
        Instance = GetModuleHandle(0);
        Renderer.Start();

        Demo = args.Contains("--demo");
        _once = new Mutex(true, Demo ? "RustyFilesUsageBubblesDemo" : "RustyFilesUsageBubbles", out bool first);
        if (!first) return 0;

        _usagePath = Path.Combine(Settings.Home, "settings.json");
        _rustyPath = Path.Combine(RustyConfigDir(), "settings.toml");

        Config = PluginConfig.Load();
        Rusty = LoadRusty();
        HasUsageBubbles = Startup.FindUsageBubbles(Config) != null;
        Settings = Demo ? new Settings { UpdateSeconds = 5, Theme = ThemeChoice.MatchWindows } : Settings.Load();
        Dark = BubbleDark(Settings);
        int anim = 1;
        SystemParametersInfo(SPI_GETCLIENTAREAANIMATION, 0, &anim, 0);
        BubbleState.DropsAllowed = anim != 0;
        Motion.Still = anim == 0;
        _usageStamp = Stamp(_usagePath);
        _rustyStamp = Stamp(_rustyPath);
        _trackerSig = TrackerSig(Settings);

        Register(HostClass, &Proc);
        Window = CreateWindowEx(WS_EX_TOOLWINDOW, HostClass, "RustyFiles Usage Bubbles", WS_POPUP, 0, 0, 0, 0, 0, 0, Instance, 0);
        if (Window == 0) return 1;
        ApplyThemeToChrome();

        if (!Demo) Startup.FollowMove();
        if (Demo) BuildDemoTrackers(); else RebuildTrackers();
        Poller.Start(Window);
        Poller.SetTrackers(Trackers);

        _ready = true;
        RecomputeLook();
        Watch(force: true, files: false);
        SetTimer(Window, WatchTimer, WatchGap, 0);
        SetTimer(Window, BgTimer, BgGap, 0);

        MSG m;
        while (GetMessage(&m, 0, 0, 0) > 0)
        {
            TranslateMessage(&m);
            DispatchMessage(&m);
        }
        Shutdown();
        return 0;
    }

    static void Shutdown()
    {
        _ready = false;
        KillTimer(Window, WatchTimer);
        KillTimer(Window, AnimTimer);
        KillTimer(Window, BgTimer);
        SettingsPanel.CloseOpen();
        _tooltip?.Dispose();
        _tooltip = null;
        foreach (var i in Islands.Values) i.Dispose();
        Islands.Clear();
    }

    static string RustyConfigDir()
    {
        var env = Environment.GetEnvironmentVariable("RUSTYFILES_CONFIG_DIR");
        if (!string.IsNullOrWhiteSpace(env)) return env;
        string? appdata = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        if (!string.IsNullOrEmpty(appdata)) return Path.Combine(appdata, "rustyfiles");
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "rustyfiles");
    }

    static string Stamp(string path)
    {
        try
        {
            var fi = new FileInfo(path);
            return fi.Exists ? $"{fi.LastWriteTimeUtc.Ticks}:{fi.Length}" : "";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return ""; }
    }

    static RustySettings LoadRusty()
    {
        try
        {
            return File.Exists(_rustyPath) ? RustySettings.Parse(File.ReadAllText(_rustyPath)) : new RustySettings();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return new RustySettings(); }
    }

    static bool SystemDark() => Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "SystemUsesLightTheme", 1) is 0;

    static bool WindowsIsDark() => Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is 0;

    static bool BubbleDark(Settings s) => s.Theme switch { ThemeChoice.Dark => true, ThemeChoice.Light => false, _ => WindowsIsDark() };

    static void ApplyThemeToChrome()
    {
        Native.SetMenuTheme(Look.Dark);
    }

    static void RecomputeLook()
    {
        Look = RustyLook.Compute(Rusty, SystemDark(), _docks.Count > 0, Config.MaterialOverride);
        ApplyThemeToChrome();
        SettingsPanel.Invalidate();
        _tooltip?.RefreshIfVisible();
    }

    // ---------------------------------------------------------------- settings and accounts

    static string TrackerSig(Settings s) => string.Join("|", s.Trackers.Select(t => $"{t.Provider}:{t.Folder ?? ""}:{t.Name}"));

    static void RebuildTrackers()
    {
        var list = new List<TrackerRuntime>();
        for (int i = 0; i < Settings.Trackers.Count; i++)
        {
            var cfg = Settings.Trackers[i];
            list.Add(new TrackerRuntime(cfg, Source.For(cfg), i));
        }
        Trackers = list;
        _runtimesVersion++;
        if (Window != 0) Poller.SetTrackers(list);
    }

    static void BuildDemoTrackers()
    {
        var now = DateTimeOffset.UtcNow;
        Settings.ShowFiveHour = true;
        Settings.Trackers =
        [
            new TrackerConfig { Provider = Provider.Claude, Name = "Personal" },
            new TrackerConfig { Provider = Provider.Codex, Name = "Codex" },
            new TrackerConfig { Provider = Provider.OpenCode, Name = "Studio" }
        ];
        Reading[] readings =
        [
            new(ReadState.Ok, new Limit(42, now.AddHours(80)), new Limit(18, now.AddHours(3)), now),
            new(ReadState.Ok, new Limit(76, now.AddHours(50)), new Limit(54, now.AddHours(2)), now),
            new(ReadState.Ok, new Limit(100, now.AddHours(120)), new Limit(33, now.AddHours(3)), now)
        ];
        var list = new List<TrackerRuntime>();
        for (int i = 0; i < Settings.Trackers.Count; i++)
            list.Add(new TrackerRuntime(Settings.Trackers[i], new DemoSource(readings[i]), i));
        Trackers = list;
        _runtimesVersion++;
    }

    static void ReloadUsageSettings()
    {
        if (Demo) return;
        var next = Settings.Load();
        next.Fix();
        string sig = TrackerSig(next);
        bool accountsChanged = sig != _trackerSig;
        Settings = next;
        _trackerSig = sig;
        Dark = BubbleDark(Settings);
        _settingsVersion++;
        if (accountsChanged) RebuildTrackers();
        Poller.CheckNow();
        if (_ready) Watch(force: true, files: false);
        SettingsPanel.Invalidate();
        _tooltip?.RefreshIfVisible();
    }

    public static void SaveUsageSettings()
    {
        if (Demo) return;
        Settings.Save();
        _usageStamp = Stamp(_usagePath);
    }

    /// <summary>A setting changed in the flyout. Saved at once unless a slider is being dragged (`save` false).</summary>
    public static void UsageSettingsChanged(bool save)
    {
        if (save) SaveUsageSettings();
        Dark = BubbleDark(Settings);
        _settingsVersion++;
        if (_ready) Watch(force: true, files: false);
        SettingsPanel.Invalidate();
    }

    /// <summary>Asks every account for a fresh read now, even one waiting out a failure back-off.</summary>
    public static void RefreshNow()
    {
        foreach (var t in Trackers) t.Source.ReadNow = true;
        Poller.CheckNow();
    }

    /// <summary>The user chose another island background material in the flyout (or returned to "follow RustyFiles").</summary>
    public static void MaterialChanged()
    {
        if (!Demo) Config.Save();
        Look = RustyLook.Compute(Rusty, SystemDark(), _docks.Count > 0, Config.MaterialOverride);
        ApplyThemeToChrome();
        if (_ready) Watch(force: true, files: false);
        SettingsPanel.Invalidate();
        _tooltip?.RefreshIfVisible();
    }

    public static void VisibilityChanged()
    {
        _visibilityVersion++;
        if (_ready) Watch(force: true, files: false);
        SettingsPanel.Invalidate();
    }

    // ---------------------------------------------------------------- watching the Dock

    static void Watch(bool force = false, bool files = true)
    {
        if (!_ready) return;

        bool lookChanged = false;
        if (files)
        {
            string rs = Stamp(_rustyPath);
            if (rs != _rustyStamp)
            {
                _rustyStamp = rs;
                var parsed = LoadRusty();
                if (parsed.DockSize != Rusty.DockSize || parsed.SideSame != Rusty.SideSame || parsed.SideSize != Rusty.SideSize
                    || parsed.SideTall != Rusty.SideTall || parsed.CornerRadius != Rusty.CornerRadius || parsed.Opaque != Rusty.Opaque
                    || parsed.Performance != Rusty.Performance || parsed.Opacity != Rusty.Opacity || parsed.BarAppTheme != Rusty.BarAppTheme
                    || parsed.BackdropAlways != Rusty.BackdropAlways || parsed.MaximizedBackdrop != Rusty.MaximizedBackdrop
                    || parsed.Theme != Rusty.Theme || parsed.Backdrop != Rusty.Backdrop || parsed.Position != Rusty.Position
                    || parsed.ThinWhenMaximized != Rusty.ThinWhenMaximized || parsed.AllMonitors != Rusty.AllMonitors
                    || parsed.DockEnabled != Rusty.DockEnabled)
                {
                    Rusty = parsed;
                    lookChanged = true;
                }
            }
            if (!Demo)
            {
                string us = Stamp(_usagePath);
                if (us != _usageStamp)
                {
                    _usageStamp = us;
                    ReloadUsageSettings();
                }
            }
        }
        if (lookChanged) RecomputeLook();

        _monitors = DockScanner.Monitors();
        _docks = DockScanner.ScanDock(Rusty, Look, _monitors);
        bool found = _docks.Count > 0;
        if (Look.Valid != found)
        {
            Look = Look with { Valid = found };
            SettingsPanel.Invalidate();
        }

        var seen = new HashSet<string>();
        foreach (var dock in _docks)
        {
            seen.Add(dock.Monitor.Device);
            if (!Islands.TryGetValue(dock.Monitor.Device, out var island))
            {
                island = new IslandWindow(dock.Monitor.Device);
                Islands[dock.Monitor.Device] = island;
            }
            island.Update(dock, Look, Trackers, Settings, Dark, Config, _runtimesVersion, _settingsVersion, _visibilityVersion);
        }
        foreach (var device in Islands.Keys.Where(k => !seen.Contains(k)).ToList())
        {
            SettingsPanel.CloseIfOn(device);
            Islands[device].Dispose();
            Islands.Remove(device);
        }
        if (Islands.Values.Any(i => i.Visible)) EnsureAnimation();
        _tooltip?.RefreshIfVisible();
        _ = force;
    }

    // ---------------------------------------------------------------- animation clock

    static void StartAnim(int ms)
    {
        if (Window == 0) return;
        if (_animOn) KillTimer(Window, AnimTimer);
        _lastTick = Stopwatch.GetTimestamp();
        _animMs = ms;
        _animOn = true;
        SetTimer(Window, AnimTimer, (uint)ms, 0);
    }

    static void StopAnim()
    {
        if (!_animOn) return;
        KillTimer(Window, AnimTimer);
        _animOn = false;
    }

    static void EnsureAnimation()
    {
        if (_screenOff || _animOn || Window == 0) return;
        StartAnim(RestGap);
    }

    /// <summary>Starts the fast clock now: new usage, a new drop, a new island.</summary>
    public static void WakeAnimation()
    {
        if (_screenOff || Window == 0) return;
        _animFast = true;
        if (!_animOn) StartAnim(FastGap);
        else if (_animMs != FastGap) StartAnim(FastGap);
    }

    static void TickAnimation()
    {
        if (_screenOff) { StopAnim(); return; }
        long now = Stopwatch.GetTimestamp();
        float dt = Math.Clamp((float)Stopwatch.GetElapsedTime(_lastTick, now).TotalSeconds, .001f, .1f);
        _lastTick = now;
        bool fast = _animFast;
        _animFast = false;
        bool visible = false, active = false;
        foreach (var island in Islands.Values)
        {
            if (!island.Visible) continue;
            visible = true;
            fast |= island.Flow(dt);
            active |= island.Active;
        }
        if (!visible || !active)
        {
            StopAnim();
            return;
        }
        int want = fast ? FastGap : RestGap;
        if (want != _animMs) StartAnim(want);
    }

    // ---------------------------------------------------------------- UI glue

    public static void ShowTooltip(IslandWindow island, int bubble)
    {
        if (!_ready || SettingsPanel.IsOpenFor(island)) return;
        var dock = _docks.FirstOrDefault(d => d.Monitor.Device == island.Device);
        if (dock == null) return;
        _tooltip ??= new TooltipWindow();
        _tooltip.Show(island, bubble, dock.Monitor);
    }

    public static void HideTooltip(IslandWindow island) => _tooltip?.HideFor(island);

    public static void TogglePanel(IslandWindow island)
    {
        var dock = _docks.FirstOrDefault(d => d.Monitor.Device == island.Device);
        if (dock == null) return;
        _tooltip?.Hide();
        SettingsPanel.Toggle(island, dock.Monitor);
    }

    public static void ShowIslandMenu(IslandWindow island, int x, int y)
    {
        _tooltip?.Hide();
        var actions = new List<Action>();
        nint menu = CreatePopupMenu();
        void Add(string text, Action action, uint flags = 0)
        {
            actions.Add(action);
            AppendMenu(menu, flags, actions.Count, text.Replace("&", "&&"));
        }
        Add("Settings", () => TogglePanel(island));
        Add("Refresh now", RefreshNow);
        if (HasUsageBubbles) Add("Open UsageBubbles", () => Startup.OpenUsageBubbles(Config));
        AppendMenu(menu, MF_SEPARATOR, 0, null);
        Add("Exit", () => PostQuitMessage(0));
        POINT at;
        GetCursorPos(&at);
        SetForegroundWindow(Window);
        int picked = TrackPopupMenuEx(menu, TPM_RETURNCMD | TPM_RIGHTBUTTON, at.X, at.Y, Window, 0);
        DestroyMenu(menu);
        if (picked > 0) actions[picked - 1]();
    }

    public static string Describe(TrackerConfig t, Source source)
    {
        var r = source.Current;
        var now = DateTimeOffset.UtcNow;
        var s = new StringBuilder(t.FullName);
        string program = ProgramName(t.Provider);
        if (r.Week == null && r.Five == null && r.Month == null)
        {
            return s.Append('\n').Append(r.State switch
            {
                ReadState.Loading => "Reading usage...",
                ReadState.SignedOut => "Not signed in. Sign in with UsageBubbles, then refresh.",
                ReadState.NoPlan => "This account has no OpenCode Go plan, so there is no limit to show.",
                ReadState.NotInstalled => $"{program} isn't installed on this PC.",
                _ when t.Provider == Provider.OpenCode => "Couldn't read usage from OpenCode. Trying again soon.",
                _ => $"Couldn't read usage from {program}. Trying again soon."
            }).ToString();
        }
        if (r.Month != null) Line("Monthly", r.Month, "");
        Line("Weekly", r.Week, "No weekly limit on this plan");
        Line("5-hour", r.Five, "No 5-hour limit on this plan");
        s.Append($"\nLast read {Renderer.Time(r.ReadAt)}");
        if (r.State != ReadState.Ok) s.Append(". The latest try failed; trying again soon.");
        return s.ToString();

        void Line(string name, Limit? limit, string none)
        {
            if (limit?.At(now) is not { } l)
            {
                s.Append('\n').Append(none);
                return;
            }
            s.Append($"\n{name}: {l.Shown}% used");
            if (l.Reset is not { } reset) return;
            var left = reset - now;
            string wait = left.Days > 0 ? $"{left.Days} d {left.Hours} h" : $"{left.Hours} h {left.Minutes} min";
            s.Append($", resets {Renderer.Day(reset)} {Renderer.Time(reset)} (in {wait})");
        }
    }

    public static string DescribeShort(Source source)
    {
        var r = source.Current;
        var now = DateTimeOffset.UtcNow;
        if (r.State == ReadState.Loading) return "Reading usage…";
        if (r.State == ReadState.SignedOut) return "Not signed in";
        if (r.State == ReadState.NoPlan) return "No OpenCode Go plan";
        if (r.State == ReadState.NotInstalled) return "Program not installed";
        var month = r.Month?.At(now);
        var week = r.Week?.At(now);
        var five = r.Five?.At(now);
        Limit? main = month is { Shown: >= 100 } ? month : week ?? five;
        if (main is not { } m) return r.State == ReadState.Failed ? "Retrying…" : "No limit on this plan";
        var sb = new StringBuilder();
        string name = month is { Shown: >= 100 } ? "Monthly" : week != null ? "Weekly" : "5-hour";
        sb.Append($"{name} {m.Shown}%");
        if (name != "5-hour" && five is { } f && PluginApp.Settings.ShowFiveHour) sb.Append($" · 5h {f.Shown}%");
        if (r.State == ReadState.Failed) sb.Append(" · retrying");
        return sb.ToString();
    }

    static string ProgramName(Provider p) => p == Provider.Claude ? "Claude Code" : p.ToString();

    public static void Register(string name, delegate* unmanaged<nint, uint, nint, nint, nint> proc, uint style = 0)
    {
        fixed (char* n = name)
        {
            var c = new WNDCLASSEX
            {
                Size = (uint)sizeof(WNDCLASSEX), Style = style, Proc = proc, Instance = Instance, Cursor = LoadCursor(0, IDC_ARROW), Name = n
            };
            RegisterClassEx(&c);
        }
    }

    [UnmanagedCallersOnly]
    static nint Proc(nint h, uint msg, nint w, nint l)
    {
        switch (msg)
        {
            case UsageChanged:
                int index = (int)w;
                foreach (var island in Islands.Values) island.UsageChanged(index);
                SettingsPanel.Invalidate();
                _tooltip?.RefreshIfVisible();
                WakeAnimation();
                return 0;
            case WM_TIMER:
                if (w == WatchTimer) Watch();
                else if (w == AnimTimer) TickAnimation();
                else if (w == BgTimer && !_screenOff)
                {
                    foreach (var island in Islands.Values) island.RefreshBackground();
                }
                return 0;
            case WM_POWERBROADCAST:
                if (w == PBT_POWERSETTINGCHANGE)
                {
                    _screenOff = ((int*)l)[5] == 0;
                    if (_screenOff) StopAnim();
                    else EnsureAnimation();
                }
                return 1;
            case WM_DISPLAYCHANGE:
                Watch(force: true, files: false);
                return 0;
            case WM_SETTINGCHANGE:
            case WM_THEMECHANGED:
                Rusty = LoadRusty();
                RecomputeLook();
                Dark = BubbleDark(Settings);
                _settingsVersion++;
                Watch(force: true, files: false);
                return 0;
            case WM_QUERYENDSESSION:
                return 1;
            case WM_CLOSE:
                PostQuitMessage(0);
                return 0;
        }
        return DefWindowProc(h, msg, w, l);
    }
}
