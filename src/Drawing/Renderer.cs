using static UsageBubbles.Native;

namespace UsageBubbles;

/// <summary>Draws one tracker. All shapes use a 100 x 100 space that is scaled to the tracker's size.</summary>
static unsafe class Renderer
{
    /// <summary>From this size at 100% scaling there is room for names and a second number.</summary>
    public const int BigFrom = 64;

    /// <summary>The width of the empty ring around the logo.</summary>
    public const float BadgeGap = 2;

    /// <summary>The colours of a theme as 0xRRGGBB. Pill, the background of a group, has its opacity in front.</summary>
    readonly record struct Colours(uint Face, uint Text, uint Green, uint Orange, uint Red, uint Pill, uint Unknown, float Tint);

    static readonly Colours
        DarkTheme = new(0x1C242B, 0xF5F8FA, 0x4CC38A, 0xF5A03C, 0xFF6166, 0xB30D1A20, 0x7C8A95, .5f),
        LightTheme = new(0xFFFFFF, 0x16212B, 0x1F8A4C, 0xC96A00, 0xCC1F2D, 0xA6FFFFFF, 0x84929D, .38f);

    static nint _bold, _regular, _format; // the fonts, and the way text is measured
    static float _boldAscent, _regularAscent;

    // about the drawing in progress
    static float _tall;
    static bool _wet;
    static Bowl _main, _inner;

    static Colours ThemeFor(bool dark) => dark ? DarkTheme : LightTheme;

    /// <summary>Starts the Windows drawing library and loads the fonts.</summary>
    public static void Start()
    {
        nint token;
        var input = new GdiplusInput { Version = 1 };
        GdiplusStartup(&token, &input, 0);
        (_bold, _boldAscent) = Family("Bahnschrift SemiBold Condensed", "Bahnschrift", "Segoe UI Semibold");
        (_regular, _regularAscent) = Family("Bahnschrift Condensed", "Bahnschrift", "Segoe UI");
        nint format;
        GdipStringFormatGetGenericTypographic(&format);
        _format = format;
    }

    /// <summary>Finds the first of these fonts that is installed, and how far its letters reach above the baseline.</summary>
    static (nint, float) Family(params ReadOnlySpan<string> names)
    {
        foreach (var n in names)
        {
            nint f;
            if (GdipCreateFontFamilyFromName(n, 0, &f) != 0) continue;
            ushort em, ascent;
            GdipGetEmHeight(f, 0, &em);
            GdipGetCellAscent(f, 0, &ascent);
            return (f, (float)ascent / em);
        }
        return (0, 1);
    }

    /// <summary>Whether a font is installed.</summary>
    public static bool HasFont(string name)
    {
        nint f;
        return GdipCreateFontFamilyFromName(name, 0, &f) == 0 && GdipDeleteFontFamily(f) == 0;
    }

    /// <summary>A slightly lighter version of a colour, for what is under the mouse.</summary>
    public static uint Lighter(uint c) => c + ((0xFFFFFF - c >> 3) & 0x1F1F1F);

    /// <summary>The colour of level 0 (low), 1 (middle) or 2 (high): the user's own, or else the theme's.</summary>
    public static uint LevelColor(Settings s, int level, bool dark)
    {
        var t = ThemeFor(dark);
        return level switch { 0 => s.Green ?? t.Green, 1 => s.Orange ?? t.Orange, _ => s.Red ?? t.Red };
    }

    static uint ColorFor(Settings s, int percent, bool dark) =>
        LevelColor(s, percent >= s.RedFrom ? 2 : percent >= s.OrangeFrom ? 1 : 0, dark);

    /// <summary>
    /// Draws into a premultiplied 32-bit buffer that starts out fully transparent. The bubbles are drawn empty,
    /// or full to the top when wet is set.
    /// </summary>
    public static void Draw(void* bits, in View view, in Scene scene, bool wet, out Bowl main, out Bowl inner)
    {
        _wet = wet;
        _tall = view.Dip >= BigFrom ? 1 : 1.35f;
        _main = _inner = default;
        nint bmp, g;
        GdipCreateBitmapFromScan0(view.W, view.H, view.W * 4, PixelFormat32bppPARGB, bits, &bmp);
        GdipGetImageGraphicsContext(bmp, &g);
        GdipSetSmoothingMode(g, SmoothingModeAntiAlias);
        GdipSetPixelOffsetMode(g, PixelOffsetModeHalf);
        if (view.Slice != Slice.Alone) Pill(g, view.W, view.H, view.Slice, ThemeFor(scene.Dark).Pill);
        GdipTranslateWorldTransform(g, view.Left, view.Top, 0);
        GdipScaleWorldTransform(g, view.Px / 100f, view.Px / 100f, 0);
        Face(g, view.Dip, scene);
        Badge(g, view.Dip, scene.Provider, scene.Dark);
        GdipDeleteGraphics(g);
        GdipDisposeImage(bmp);
        main = _main;
        inner = _inner;
    }

    /// <summary>Draws the bubbles and the text in them.</summary>
    static void Face(nint g, int dip, in Scene scene)
    {
        var (_, r, name, s, dark, now) = scene;
        var t = ThemeFor(dark);
        uint face = t.Face, text = t.Text;
        bool big = dip >= BigFrom;
        float tint = t.Tint;

        // plans without a weekly limit show the 5-hour one in the main circle
        Limit? main = r.Main(now) ?? r.Five?.At(now), inner = r.Week != null && s.ShowFiveHour ? r.Five?.At(now) : null;
        if (s.SwapLimits && main is not null && inner is not null) (main, inner) = (inner, main);
        if (main is not { } m)
        {
            Bubble(g, 50, 47, 4, 0, t.Unknown, face, tint, 2.5f);
            string label = r.State switch { ReadState.SignedOut => dip >= 44 ? "Sign in" : "?", ReadState.NoPlan => dip >= 44 ? "No plan" : "-", ReadState.Loading => "...", _ => "!" };
            Text(g, label, label.Length > 3 ? 57 : 64, label.Length > 3 ? 22 : 40, true, text);
            return;
        }

        int p = m.Shown;
        Bubble(g, 50, 47, 4, m.Level, ColorFor(s, p, dark), face, tint, 2.5f);
        if (p >= 100 && m.Reset is { } reset)
        {
            // the account is blocked until this resets, so the date and time take the whole circle
            if (inner is { Shown: >= 100, Reset: { } later } && later > reset) reset = later;
            if (big)
            {
                Text(g, "Resets", 23, 12.5f, false, text);
                Text(g, Day(reset), 45, 21.5f, false, text);
                Text(g, Time(reset), 73.5f, 31, true, text);
            }
            else
            {
                Text(g, Day(reset), 36, 25, false, text);
                Text(g, Time(reset), 66, 34, true, text);
            }
        }
        else if (inner is { Shown: >= 100, Reset: { } five })
        {
            // the 5-hour bubble grows to make room for its reset
            uint c = ColorFor(s, 100, dark);
            if (big)
            {
                Percent(g, p, 25, 21, text);
                Bubble(g, 62, 29, 2.5f, 100, c, face, .6f, 3);
                Text(g, Day(five), 52, 15, false, text);
                Text(g, Time(five), 74, 24, true, text);
            }
            else
            {
                Bubble(g, 55, 36, 4, 100, c, face, .6f, 3);
                if (dip >= 44)
                {
                    Text(g, Day(five), 43, 20, false, text);
                    Text(g, Time(five), 67, 29, true, text);
                }
                else Text(g, Time(five), 66, 31, true, text);
            }
        }
        else if (inner is { } i)
        {
            Percent(g, p, big ? 42 : 44, big ? 33 : 37, text);
            Bubble(g, 70, big ? 20 : 18, big ? 2.5f : 4, i.Level, ColorFor(s, i.Shown, dark), face, .6f, 4);
            if (big) Percent(g, i.Shown, 76, 17, text);
        }
        else if (big)
        {
            Percent(g, p, 58, 40, text);
            Text(g, name.Length > 10 ? name[..9] + "." : name, 77, 13, false, text);
        }
        else Percent(g, p, 67, 47, text);
    }

    /// <summary>The local date as day/month.</summary>
    public static string Day(DateTimeOffset d)
    {
        var local = d.ToLocalTime();
        return $"{local.Day}/{local.Month}";
    }

    /// <summary>The local time on a 24-hour clock.</summary>
    public static string Time(DateTimeOffset d)
    {
        var local = d.ToLocalTime();
        return $"{local.Hour:00}:{local.Minute:00}";
    }

    /// <summary>
    /// The first bubble drawn is the big circle, the next one the 5-hour bubble inside it. Smaller trackers get taller waves so they still show.
    /// </summary>
    static void Bubble(nint g, float cy, float r, float line, double level, uint color, uint face, float tint, float gap)
    {
        nint b, pen;
        GdipCreateSolidFill(0xFF000000 | face, &b);
        GdipFillEllipse(g, b, 50 - r - gap, cy - r - gap, (r + gap) * 2, (r + gap) * 2);
        GdipDeleteBrush(b);
        var bowl = new Bowl { Cy = cy, R = r, Tint = tint, Tall = _tall, Level = (float)level, Color = color, Edge = r + gap };
        if (_main.R == 0) _main = bowl;
        else _inner = bowl;
        if (_wet && level > 0)
        {
            GdipCreateSolidFill((uint)(tint * 255) << 24 | color, &b);
            GdipFillEllipse(g, b, 50 - r, cy - r, r * 2, r * 2);
            GdipDeleteBrush(b);
        }
        GdipCreatePen1(0xFF000000 | color, line, 0, &pen);
        GdipDrawEllipse(g, pen, 50 - r, cy - r, r * 2, r * 2);
        GdipDeletePen(pen);
    }

    /// <summary>Smaller trackers get a slightly larger logo so it stays recognisable.</summary>
    public static (float At, float R) BadgePlace(int dip)
    {
        float r = dip >= BigFrom ? 11.5f : 13.5f;
        return (98 - r, r);
    }

    /// <summary>The provider's logo on the lower right of the rim.</summary>
    static void Badge(nint g, int dip, Provider p, bool dark)
    {
        var (at, r) = BadgePlace(dip);
        float scale = r * 1.42f / 24;
        // ChatGPT's and OpenCode's marks have no colour of their own: black on white in dark, white on black in light
        var (back, mark) = p == Provider.Claude ? (0xD97757u, 0xFFFFFFu) : dark ? (0xFFFFFFu, 0x16181Cu) : (0x16181Cu, 0xFFFFFFu);
        Disc(g, at, r + BadgeGap, ThemeFor(dark).Face);
        Disc(g, at, r, back);
        nint b;
        GdipCreateSolidFill(0xFF000000 | mark, &b);
        GdipTranslateWorldTransform(g, at - 12 * scale, at - 12 * scale, 0);
        GdipScaleWorldTransform(g, scale, scale, 0);
        GdipFillPath(g, b, Logos.Get(p));
        GdipDeleteBrush(b);
    }

    /// <summary>A filled circle whose centre is as far from the left as from the top.</summary>
    static void Disc(nint g, float at, float r, uint color)
    {
        nint b;
        GdipCreateSolidFill(0xFF000000 | color, &b);
        GdipFillEllipse(g, b, at - r, at - r, r * 2, r * 2);
        GdipDeleteBrush(b);
    }

    /// <summary>Draws a number with a smaller percent sign. 100 is made a little narrower so it fits.</summary>
    static void Percent(nint g, int v, float baseline, float size, uint color) =>
        Text(g, v.ToString(), baseline, v >= 100 ? size * .84f : size, true, color, size * (v >= 100 ? .5f : .6f));

    /// <summary>Centres text on its visible outline. A percentSize above 0 adds a smaller % on the same baseline.</summary>
    static void Text(nint g, string s, float baseline, float size, bool bold, uint color, float percentSize = 0)
    {
        nint path, b, family = bold ? _bold : _regular;
        float ascent = bold ? _boldAscent : _regularAscent;
        RectF at = default, box;
        GdipCreatePath(FillModeWinding, &path);
        GdipAddPathString(path, s, s.Length, family, 0, size, &at, _format);
        GdipGetPathWorldBounds(path, &box, 0, 0);
        if (percentSize > 0)
        {
            at.X = box.X + box.W + size * .05f;
            at.Y = ascent * (size - percentSize);
            GdipAddPathString(path, "%", 1, family, 0, percentSize, &at, _format);
            GdipGetPathWorldBounds(path, &box, 0, 0);
        }
        float dx = 50 - box.X - box.W / 2, dy = baseline - ascent * size;
        GdipTranslateWorldTransform(g, dx, dy, 0);
        GdipCreateSolidFill(0xFF000000 | color, &b);
        GdipFillPath(g, b, path);
        GdipDeleteBrush(b);
        GdipDeletePath(path);
        GdipTranslateWorldTransform(g, -dx, -dy, 0);
    }

    /// <summary>Each grouped tracker draws its own piece of the shared pill, so a group needs no extra window.</summary>
    static void Pill(nint g, int w, int h, Slice slice, uint argb)
    {
        nint path, b;
        GdipCreatePath(FillModeWinding, &path);
        if (slice == Slice.First) GdipAddPathArc(path, 0, 0, h, h, 90, 180);
        else GdipAddPathLine(path, 0, h, 0, 0);
        if (slice == Slice.Last) GdipAddPathArc(path, w - h, 0, h, h, 270, 180);
        else GdipAddPathLine(path, w, 0, w, h);
        GdipClosePathFigure(path);
        GdipCreateSolidFill(argb, &b);
        GdipFillPath(g, b, path);
        GdipDeleteBrush(b);
        GdipDeletePath(path);
    }
}
