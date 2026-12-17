namespace UsageBubbles;

/// <summary>Small checks of the pure rules: settings parsing, theme colours and island placement. Run with `--self-test`.</summary>
static class SelfTest
{
    static int _failed;
    static readonly System.Text.StringBuilder Log = new();

    static void Check(bool ok, string name)
    {
        Log.AppendLine($"{(ok ? "ok  " : "FAIL")} {name}");
        if (!ok) _failed++;
    }

    static void Eq<T>(T actual, T expected, string name) => Check(EqualityComparer<T>.Default.Equals(actual, expected), $"{name} (got {actual}, want {expected})");

    public static int Run()
    {
        try
        {
            TestToml();
            TestLook();
            TestPlacement();
            TestKeys();
        }
        catch (Exception e)
        {
            Log.AppendLine($"FAIL exception: {e}");
            _failed++;
        }
        string path = Path.Combine(Path.GetTempPath(), "RustyFilesUsageBubbles-selftest.txt");
        try { File.WriteAllText(path, Log.ToString()); } catch (IOException) { }
        return _failed == 0 ? 0 : 1;
    }

    static void TestToml()
    {
        const string sample = """
            dock_enabled = true
            dock_size = 0.5
            dock_position = "bottom"
            dock_side_tall = false
            dock_side_same = false
            dock_side_size = 75
            dock_opaque = false
            dock_opacity = 60
            dock_corner_radius = 16
            dock_bar_app_theme = true
            dock_backdrop_always = true
            dock_maximized_backdrop = "solid"
            theme = "dark"
            backdrop = "solid"
            dock_all_monitors = true
            dock_thin_when_maximized = false
            # a comment with = and "quotes"
            """;
        var s = RustySettings.Parse(sample);
        Check(s.DockEnabled, "toml: dock_enabled");
        Eq(s.DockSize, 0.5, "toml: numeric dock_size");
        Eq(s.DockSizeFactor, 0.5, "toml: dock size factor");
        Check(!s.SideSame, "toml: side_same false");
        Eq(s.SideSize, 75, "toml: side_size");
        Eq(s.SideFactor, 0.75, "toml: side factor");
        Eq(s.CornerRadius, 16, "toml: corner radius");
        Eq(s.Opacity, 60, "toml: opacity");
        Eq(s.MaximizedBackdrop, "solid", "toml: backdrop enum");
        Eq(s.Theme, "dark", "toml: theme");
        Check(s.FollowsAppTheme, "toml: one-bar app theme detected");
        Check(!s.ThinWhenMaximized, "toml: thin switch");

        var defaults = new RustySettings();
        Eq(defaults.DockSizeFactor, 0.85, "defaults: dock size 85%");
        Eq(defaults.SideFactor, 0.85, "defaults: side islands follow dock size");
        Eq(defaults.CornerRadius, 24, "defaults: corner radius 24");
        Eq(RustySettings.Parse("dock_size = \"medium\"\n").DockSizeFactor, 1.0, "toml: legacy name medium");
        Eq(RustySettings.Parse("dock_size = \"xlarge\"\n").DockSizeFactor, 1.4, "toml: legacy name xlarge");
        Eq(RustySettings.Parse("dock_size = 9\n").DockSizeFactor, 1.5, "toml: dock size clamped");
        Eq(RustySettings.Parse("dock_side_size = 150\ndock_side_same = false\n").SideFactor, 1.5, "toml: side size clamped");
    }

    static void TestLook()
    {
        var plain = new RustySettings();
        var dark = RustyLook.Compute(plain, systemDark: true, dockFound: true);
        Eq(dark.FillRgb, 0x1C1C1Eu, "look: dark fill rgb");
        Eq(dark.Material, IslandMaterial.Glass, "look: dock islands default to Glass (HyperGlass)");
        Check(Math.Abs(dark.FillAlpha - 0.42f) < 0.001f, "look: dark glass tint alpha 0.42");
        Check(Math.Abs(dark.FallbackAlpha - 0.72f) < 0.001f, "look: dark fallback alpha 0.72");
        var light = RustyLook.Compute(plain, systemDark: false, dockFound: true);
        Eq(light.FillRgb, 0xF5F5F7u, "look: light fill rgb");
        Check(Math.Abs(light.FillAlpha - 0.50f) < 0.001f, "look: light glass tint alpha 0.50");
        Check(Math.Abs(light.FallbackAlpha - 0.78f) < 0.001f, "look: light fallback alpha 0.78");

        var opaque = RustySettings.Parse("dock_opaque = true\n");
        var opaqueLook = RustyLook.Compute(opaque, true, true);
        Check(opaqueLook.Material == IslandMaterial.Solid && Math.Abs(opaqueLook.FillAlpha - 1f) < 0.001f, "look: solid background switch forces Solid");
        var opacity = RustySettings.Parse("dock_opaque = true\ndock_opacity = 40\n");
        Check(Math.Abs(RustyLook.Compute(opacity, true, true).FillAlpha - 0.40f) < 0.001f, "look: opacity override 40%");
        var glassOpacity = RustySettings.Parse("dock_opacity = 35\n");
        Check(Math.Abs(RustyLook.Compute(glassOpacity, true, true).FillAlpha - 0.35f) < 0.001f, "look: opacity override on Glass");

        // "One bar follows the app's theme": the Appearance backdrop picks the material
        foreach (var (backdrop, want) in new[] { ("mica", IslandMaterial.Mica), ("micaalt", IslandMaterial.MicaAlt), ("acrylic", IslandMaterial.Acrylic), ("glass", IslandMaterial.Glass), ("solid", IslandMaterial.Solid) })
        {
            var rs = RustySettings.Parse($"dock_bar_app_theme = true\ndock_backdrop_always = true\ndock_maximized_backdrop = \"blur\"\ntheme = \"dark\"\nbackdrop = \"{backdrop}\"\n");
            var lk = RustyLook.Compute(rs, systemDark: false, dockFound: true);
            Eq(lk.Material, want, $"look: follows RustyFiles backdrop {backdrop}");
            if (want != IslandMaterial.Solid) Check(lk.MaterialPickedByRustyFiles, $"look: backdrop {backdrop} is the picked material");
        }
        var app = RustySettings.Parse("dock_bar_app_theme = true\ndock_backdrop_always = true\ndock_maximized_backdrop = \"blur\"\ntheme = \"light\"\nbackdrop = \"mica\"\n");
        var appLight = RustyLook.Compute(app, systemDark: true, dockFound: true);
        Eq(appLight.FillRgb, 0xF9F9F9u, "look: app theme light follows the app, not the system");
        Check(!appLight.Dark, "look: app theme light look");
        Check(appLight.Material == IslandMaterial.Mica, "look: app theme Mica material");

        var black = RustySettings.Parse("dock_bar_app_theme = true\ndock_backdrop_always = true\ndock_maximized_backdrop = \"solid\"\ntheme = \"black\"\n");
        var blackLook = RustyLook.Compute(black, systemDark: false, dockFound: true);
        Eq(blackLook.FillRgb, 0u, "look: OLED black theme fill");
        Check(blackLook.Plain && blackLook.Material == IslandMaterial.Solid && Math.Abs(blackLook.FillAlpha - 1f) < 0.001f, "look: OLED black is solid");

        // plugin override: forces a material unless RustyFiles itself is in solid mode
        Eq(RustyLook.Compute(plain, true, true, "solid").Material, IslandMaterial.Solid, "look: override solid");
        Eq(RustyLook.Compute(plain, true, true, "acrylic").Material, IslandMaterial.Acrylic, "look: override acrylic");
        Eq(RustyLook.Compute(plain, true, true, "micaalt").Material, IslandMaterial.MicaAlt, "look: override micaalt");
        Eq(RustyLook.Compute(plain, true, true, "nonsense").Material, IslandMaterial.Glass, "look: unknown override falls back to following");
        Eq(RustyLook.Compute(opaque, true, true, "glass").Material, IslandMaterial.Solid, "look: solid switch wins over override");

        var sized = RustySettings.Parse("dock_size = 0.5\ndock_side_same = false\ndock_side_size = 75\ndock_corner_radius = 16\n");
        var sl = RustyLook.Compute(sized, true, true);
        Eq(sl.SideHeightPx(1.0f), 36, "look: 36 px side island at 100% DPI");
        Eq(sl.SideHeightPx(1.5f), 54, "look: 54 px side island at 150% DPI");
        Eq(sl.RadiusPx(1.0f, 36), 12, "look: corner radius 16 * 0.75");
        Eq(sl.UnitPx(1.0f), 0.5f, "look: dock unit = dpi * dock size");
    }

    static void TestPlacement()
    {
        var mon = new MonitorInfo2(@"\\.\DISPLAY1", 3840, 545, 5760, 1625, 3840, 545, 5760, 1585, 1.0f, false);
        var right = new ScreenRect(5646, 1587, 5744, 1623);
        var others = new List<ScreenRect> { new(4483, 1574, 5117, 1621), new(3836, 1587, 4043, 1623) };
        var dock = new DockMonitor(mon, new DockIsland(0x1234, right, mon.Device), others);
        var placed = DockScanner.PlaceIsland(dock, 150, 4);
        Check(placed == new ScreenRect(5492, 1587, 5642, 1623), $"place: immediate left with 4 px gap (got {placed})");
        // a middle island lying over the preferred spot: the island moves to the blocker's left rather than covering it
        var tight = dock with { Others = [new ScreenRect(4483, 1574, 5600, 1621)] };
        Check(DockScanner.PlaceIsland(tight, 150, 4) == new ScreenRect(4329, 1587, 4479, 1623), "place: moves left of a covering neighbour");
        // no room on either side of the neighbour: no island rather than an overlapping one
        var full = dock with { Others = [new ScreenRect(3840, 1574, 5640, 1621)] };
        Check(DockScanner.PlaceIsland(full, 150, 4) == null, "place: no room means no island rather than covering a neighbour");
        var room = dock with { Others = [new ScreenRect(4483, 1574, 5300, 1621)] };
        Check(DockScanner.PlaceIsland(room, 150, 4) == new ScreenRect(5492, 1587, 5642, 1623), "place: non-overlapping preferred spot kept");
        Check(DockScanner.PlaceIsland(room, 300, 4) == new ScreenRect(5342, 1587, 5642, 1623), "place: wide island still fits in free room");
        // the real layout of the 150 % primary monitor (side unit 1.125, unit 0.75)
        var hi = new MonitorInfo2(@"\\.\DISPLAY2", 0, 0, 3840, 2160, 0, 0, 3840, 2100, 1.5f, true);
        var hiRight = new ScreenRect(3840 - 9 - 146, 2100 - 3 - 54, 3840 - 9, 2100 - 3);
        var hiDock = new DockMonitor(hi, new DockIsland(0x5678, hiRight, hi.Device), []);
        var hiPlaced = DockScanner.PlaceIsland(hiDock, 227, 6);
        Check(hiPlaced == new ScreenRect(3685 - 6 - 227, 2043, 3679, 2097), $"place: primary 150% geometry (got {hiPlaced})");
    }

    static void TestKeys()
    {
        var a = new TrackerConfig { Provider = Provider.Codex, Folder = @"C:\x\codex-2", Name = "Account 2" };
        var b = new TrackerConfig { Provider = Provider.Codex, Folder = @"C:\x\codex-2", Name = "Account 2" };
        Eq(PluginConfig.Key(a), PluginConfig.Key(b), "config: tracker key stable");
        var c = new PluginConfig();
        c.SetHidden(a, true);
        Check(c.IsHidden(b) && !c.IsHidden(new TrackerConfig { Provider = Provider.Claude, Name = "Claude" }), "config: hidden account matches same key only");
        c.SetHidden(b, false);
        Check(!c.IsHidden(a), "config: unhide");
    }
}
