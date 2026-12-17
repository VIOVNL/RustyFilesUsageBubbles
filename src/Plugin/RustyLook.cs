using System.Globalization;
using System.Text;

namespace UsageBubbles;

/// <summary>The island background material the plugin paints.</summary>
enum IslandMaterial { Glass, Mica, MicaAlt, Acrylic, Solid }

/// <summary>
/// The rustyfiles Dock settings this plugin follows. rustyfiles keeps them in `%APPDATA%\rustyfiles\settings.toml`; the file is a
/// flat TOML table, so a small reader is enough and avoids another dependency. Defaults match rustyfiles' own Settings::default.
/// </summary>
sealed class RustySettings
{
    public bool DockEnabled = false;
    public double DockSize = 0.85;
    public bool SideSame = true;
    public int SideSize = 100;
    public bool SideTall = false;
    public int CornerRadius = 24;
    public bool Opaque = false;
    public bool Performance = false;
    public int? Opacity = null;
    public bool BarAppTheme = false;
    public bool BackdropAlways = false;
    public string MaximizedBackdrop = "off";
    public string Position = "bottom";
    public string Theme = "system";
    public string Backdrop = "mica";
    public bool AllMonitors = true;
    public bool ThinWhenMaximized = true;
    public bool AdaptiveTone = true;

    /// <summary>Settings › Dock › "One bar follows the app's theme": only in the One bar style, as rustyfiles reads it.</summary>
    public bool FollowsAppTheme => BarAppTheme && BackdropAlways && MaximizedBackdrop != "off";

    public double DockSizeFactor => Math.Clamp(DockSize, 0.5, 1.5);

    public double SideFactor => SideSame || SideSize == 0 ? DockSizeFactor : Math.Clamp(SideSize / 100.0, 0.5, 1.5);

    /// <summary>Reads the keys the plugin uses from settings.toml's text. Unknown keys are ignored.</summary>
    public static RustySettings Parse(string text)
    {
        var s = new RustySettings();
        if (string.IsNullOrEmpty(text)) return s;
        foreach (var raw in text.Split('\n'))
        {
            var line = StripComment(raw).Trim();
            if (line.Length == 0 || line[0] == '[') continue;
            int eq = line.IndexOf('=');
            if (eq <= 0) continue;
            string key = line[..eq].Trim(), value = line[(eq + 1)..].Trim();
            switch (key)
            {
                case "dock_enabled": s.DockEnabled = Bool(value, s.DockEnabled); break;
                case "dock_size": s.DockSize = DockSizeValue(value, s.DockSize); break;
                case "dock_side_same": s.SideSame = Bool(value, s.SideSame); break;
                case "dock_side_size": s.SideSize = (int)Math.Clamp(Number(value, s.SideSize), 0, 255); break;
                case "dock_side_tall": s.SideTall = Bool(value, s.SideTall); break;
                case "dock_corner_radius": s.CornerRadius = (int)Math.Clamp(Number(value, s.CornerRadius), 0, 32); break;
                case "dock_opaque": s.Opaque = Bool(value, s.Opaque); break;
                case "dock_performance": s.Performance = Bool(value, s.Performance); break;
                case "dock_opacity":
                    if (long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out long op)) s.Opacity = (int)Math.Clamp(op, 0, 100);
                    break;
                case "dock_bar_app_theme": s.BarAppTheme = Bool(value, s.BarAppTheme); break;
                case "dock_backdrop_always": s.BackdropAlways = Bool(value, s.BackdropAlways); break;
                case "dock_maximized_backdrop": s.MaximizedBackdrop = Str(value, s.MaximizedBackdrop); break;
                case "dock_position": s.Position = Str(value, s.Position); break;
                case "theme": s.Theme = Str(value, s.Theme); break;
                case "backdrop": s.Backdrop = Str(value, s.Backdrop); break;
                case "dock_all_monitors": s.AllMonitors = Bool(value, s.AllMonitors); break;
                case "dock_thin_when_maximized": s.ThinWhenMaximized = Bool(value, s.ThinWhenMaximized); break;
                case "dock_adaptive_tone": s.AdaptiveTone = Bool(value, s.AdaptiveTone); break;
            }
        }
        return s;
    }

    static string StripComment(string line)
    {
        bool quoted = false;
        for (int i = 0; i < line.Length; i++)
        {
            if (line[i] == '"' && (i == 0 || line[i - 1] != '\\')) quoted = !quoted;
            else if (line[i] == '#' && !quoted) return line[..i];
        }
        return line;
    }

    static bool Bool(string value, bool fallback) => value == "true" ? true : value == "false" ? false : fallback;

    static double Number(string value, double fallback) =>
        double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && double.IsFinite(v) ? v : fallback;

    static string Str(string value, string fallback)
    {
        if (value.Length >= 2 && value[0] == '"' && value[^1] == '"')
        {
            var sb = new StringBuilder();
            for (int i = 1; i < value.Length - 1; i++)
            {
                if (value[i] == '\\' && i + 1 < value.Length - 1)
                {
                    i++;
                    sb.Append(value[i] switch { 'n' => '\n', 't' => '\t', _ => value[i] });
                }
                else sb.Append(value[i]);
            }
            return sb.ToString();
        }
        return fallback;
    }

    static double DockSizeValue(string value, double fallback)
    {
        if (value.Length >= 2 && value[0] == '"' && value[^1] == '"')
        {
            return Str(value, "") switch
            {
                "small" => 0.85,
                "medium" => 1.0,
                "large" => 1.2,
                "xlarge" => 1.4,
                _ => fallback
            };
        }
        return Math.Clamp(Number(value, fallback), 0.5, 1.5);
    }
}

/// <summary>The island and settings-panel colours and sizes worked out from RustyFiles' settings and the system theme.</summary>
sealed record RustyLook
{
    public bool Valid { get; init; } = true;
    public bool Dark { get; init; }
    public uint FillRgb { get; init; }
    /// <summary>The background's final opacity: 1, or the Dock's opacity override (0..1).</summary>
    public float FillAlpha { get; init; }
    /// <summary>The colour the blurred backdrop is tinted towards (dark glass is darker than the Dock's light/glass fill).</summary>
    public uint MaterialTintRgb { get; init; }
    /// <summary>How much of the blurred backdrop is replaced by the tint colour (0..1) for blur materials.</summary>
    public float MaterialTint { get; init; }
    /// <summary>Blur radius in Dock units (times the side-island unit) for the blur materials.</summary>
    public float BlurUnits { get; init; }
    /// <summary>What to paint when the screen behind cannot be captured (or the user chose Solid).</summary>
    public float FallbackAlpha { get; init; }
    public uint TextRgb { get; init; }
    public uint SoftRgb { get; init; }
    public float SeparatorAlpha { get; init; }
    public float HoverAlpha { get; init; }
    public float RadiusUnits { get; init; }
    public float SideFactor { get; init; } = 1.0f;
    public float DockSizeFactor { get; init; } = 1.0f;
    public int SideHeightUnits { get; init; } = 48;
    public bool FollowsAppTheme { get; init; }
    public bool Plain { get; init; }
    /// <summary>Dock › "The glass's tone follows what is behind it": dark glass over a bright backdrop turns light.</summary>
    public bool AdaptiveTone { get; init; } = true;
    public string Position { get; init; } = "bottom";
    public IslandMaterial Material { get; init; } = IslandMaterial.Glass;
    /// <summary>True when the material comes from RustyFiles' Appearance backdrop while "One bar follows the app's theme" is on.</summary>
    public bool MaterialPickedByRustyFiles { get; init; }

    public bool Blurred => Material != IslandMaterial.Solid;

    public static RustyLook Compute(RustySettings s, bool systemDark) => Compute(s, systemDark, true, "");

    public static RustyLook Compute(RustySettings s, bool systemDark, bool dockFound) => Compute(s, systemDark, dockFound, "");

    public static RustyLook Compute(RustySettings s, bool systemDark, bool dockFound, string materialOverride)
    {
        bool follows = s.FollowsAppTheme;
        bool dark = follows
            ? s.Theme switch { "light" => false, "dark" or "black" => true, _ => systemDark }
            : systemDark;
        bool themeSolid = follows && (s.Theme == "black" || s.Backdrop == "solid" || s.MaximizedBackdrop == "solid");
        bool plain = s.Opaque || s.Performance || themeSolid;

        // Which material the side islands show:
        // - RustyFiles' own switch "solid background" (or performance mode, or a solid app theme) always wins.
        // - With "One bar follows the app's theme", the app's backdrop (Mica / Mica Alt / Acrylic / Solid / Glass) is the material.
        // - Otherwise RustyFiles' islands stand on HyperGlass (our closest external match is Glass).
        // - The plugin lets the user force one material in its settings; empty means follow RustyFiles.
        IslandMaterial material;
        bool picked = false;
        if (!string.IsNullOrEmpty(materialOverride) && TryMaterial(materialOverride, out var forced) && !plain)
        {
            material = forced;
        }
        else if (plain)
        {
            material = IslandMaterial.Solid;
        }
        else if (follows)
        {
            picked = true;
            material = s.Backdrop switch
            {
                "solid" => IslandMaterial.Solid,
                "glass" => IslandMaterial.Glass,
                "acrylic" => IslandMaterial.Acrylic,
                "micaalt" => IslandMaterial.MicaAlt,
                "mica" => IslandMaterial.Mica,
                _ => IslandMaterial.Mica
            };
        }
        else
        {
            material = IslandMaterial.Glass;
        }

        uint rgb;
        uint text, soft;
        if (follows)
        {
            // dock/look.rs: app_theme + solid_bar_rgb. Custom theme.toml palettes are not read; the built-in three are.
            rgb = s.Theme == "black" ? 0u : dark ? 0x2C2C2Cu : 0xF9F9F9u;
            text = dark ? 0xF2F2F2u : 0x1A1A1Au;
            soft = dark ? 0xB0B0B0u : 0x5E5E64u;
        }
        else
        {
            // dock/look.rs: the Dock's own light / dark glass tones
            rgb = dark ? 0x1C1C1Eu : 0xF5F5F7u;
            text = dark ? 0xFFFFFFu : 0x1A1A1Au;
            soft = dark ? 0xB3B3B8u : 0x5A5A60u;
        }

        // How each material treats the captured backdrop: blur radius (Dock units) and how strongly it is tinted towards the theme.
        // Dark glass leans towards near-black (RustyFiles' dark glass sits slightly darker than what is behind it), not
        // towards the lighter fallback fill: the pill's interior must stay dark with light only along the rim.
        float tint = material switch
        {
            IslandMaterial.Glass => dark ? 0.26f : 0.34f,
            IslandMaterial.Acrylic => dark ? 0.38f : 0.45f,
            IslandMaterial.Mica => dark ? 0.56f : 0.62f,
            IslandMaterial.MicaAlt => dark ? 0.46f : 0.54f,
            _ => 1.0f
        };
        uint tintRgb = follows ? rgb : dark ? 0x101013u : 0xF7F7FAu;
        float blur = material switch
        {
            IslandMaterial.Glass => 12f,
            IslandMaterial.Acrylic => 16f,
            IslandMaterial.Mica => 26f,
            IslandMaterial.MicaAlt => 23f,
            _ => 0f
        };
        float opacity = s.Opacity is int o ? Math.Clamp(o, 0, 100) / 100f : 1.0f;
        float fallback = s.Opacity is int fo ? Math.Clamp(fo, 0, 100) / 100f : plain ? 1.0f : dark ? 0.72f : 0.78f;
        if (material == IslandMaterial.Solid) fallback = opacity;

        return new RustyLook
        {
            Valid = dockFound,
            Dark = dark,
            FillRgb = rgb,
            FillAlpha = opacity,
            FallbackAlpha = fallback,
            MaterialTintRgb = tintRgb,
            MaterialTint = tint,
            BlurUnits = blur,
            TextRgb = text,
            SoftRgb = soft,
            SeparatorAlpha = dark ? 0.22f : 0.20f,
            HoverAlpha = dark ? 0.10f : 0.08f,
            RadiusUnits = s.CornerRadius,
            SideFactor = (float)s.SideFactor,
            DockSizeFactor = (float)s.DockSizeFactor,
            SideHeightUnits = s.SideTall ? 72 : 48,
            FollowsAppTheme = follows,
            Plain = plain,
            AdaptiveTone = s.AdaptiveTone,
            Position = s.Position,
            Material = material,
            MaterialPickedByRustyFiles = picked,
        };
    }

    static bool TryMaterial(string name, out IslandMaterial m)
    {
        m = name.Trim().ToLowerInvariant() switch
        {
            "glass" => IslandMaterial.Glass,
            "mica" => IslandMaterial.Mica,
            "micaalt" or "mica-alt" or "mica_alt" => IslandMaterial.MicaAlt,
            "acrylic" => IslandMaterial.Acrylic,
            "solid" => IslandMaterial.Solid,
            _ => (IslandMaterial)(-1)
        };
        return (int)m >= 0;
    }

    public static string MaterialName(IslandMaterial m) => m switch
    {
        IslandMaterial.Glass => "Glass",
        IslandMaterial.Mica => "Mica",
        IslandMaterial.MicaAlt => "Mica Alt",
        IslandMaterial.Acrylic => "Acrylic",
        _ => "Solid"
    };

    public static RustyLook None => new() { Valid = false };

    public int Px(float units, float dpiScale) => (int)MathF.Round(units * dpiScale, MidpointRounding.AwayFromZero);

    public float UnitPx(float dpiScale) => dpiScale * DockSizeFactor;

    public float SideUnitPx(float dpiScale) => dpiScale * SideFactor;

    public int SideHeightPx(float dpiScale) => Math.Max(1, Px(SideHeightUnits, SideUnitPx(dpiScale)));

    public int RadiusPx(float dpiScale, int heightPx)
    {
        int r = (int)MathF.Round(RadiusUnits * SideUnitPx(dpiScale), MidpointRounding.AwayFromZero);
        return Math.Clamp(r, 0, heightPx / 2);
    }
}

/// <summary>A display as the plugin sees it (physical pixels, per-monitor DPI).</summary>
sealed record MonitorInfo2(string Device, int Left, int Top, int Right, int Bottom, int WorkLeft, int WorkTop, int WorkRight, int WorkBottom, float DpiScale, bool Primary)
{
    public int X => Left;
    public int Y => Top;
    public int Width => Right - Left;
    public int Height => Bottom - Top;
}
