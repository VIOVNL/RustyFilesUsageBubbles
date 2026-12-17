using System.Runtime.InteropServices;
using static UsageBubbles.Native;

namespace UsageBubbles;

/// <summary>
/// The square "Orbit" hover card for one bubble, 272 × 272 logical px. Rounded, centered and themed like the settings flyout:
/// header with provider logo and name; a large ticking dial balanced against the coloured percentage, label and progress rail;
/// the bold reset date/time and the time left in plain words centered below. A second limit gets its own compact centered row
/// with a mini clock, percentage, reset time and countdown. Only limits the account actually has are shown; never takes focus.
/// </summary>
sealed unsafe class TooltipWindow : IDisposable
{
    const string ClassName = "RustyFilesUsageBubblesTip";
    const float W = 272f, H = 272f, Pad = 16f, Cx = W / 2f;
    const nint TickTimer = 1;
    static bool _registered;
    static TooltipWindow? _self;

    nint _hwnd;
    IslandWindow? _anchor;
    int _bubble = -1;
    MonitorInfo2? _monitor;
    float _scale = 1f;
    int _w, _h;
    readonly PanelPainter _painter = new();

    public bool Visible => _hwnd != 0 && _anchor != null && IsWindowVisible(_hwnd) != 0;

    public TooltipWindow()
    {
        _self = this;
        if (!_registered)
        {
            PluginApp.Register(ClassName, &Proc, CS_DROPSHADOW);
            _registered = true;
        }
        const uint ex = WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
        _hwnd = CreateWindowEx(ex, ClassName, "Usage Bubbles", WS_POPUP, 0, 0, 1, 1, 0, 0, PluginApp.Instance, 0);
    }

    // ---------------------------------------------------------------- showing and refreshing

    public void Show(IslandWindow anchor, int bubble, MonitorInfo2 monitor)
    {
        if (_hwnd == 0 || !anchor.Visible || anchor.VisibleBubble(bubble) == null) return;
        _anchor = anchor;
        _bubble = bubble;
        _monitor = monitor;
        PlaceAndPaint();
        ShowWindow(_hwnd, SW_SHOWNOACTIVATE);
        SetTimer(_hwnd, TickTimer, 200, 0); // keeps the little clock and the remaining time ticking
    }

    public void HideFor(IslandWindow anchor)
    {
        if (_anchor == anchor) Hide();
    }

    public void Hide()
    {
        if (_hwnd != 0) KillTimer(_hwnd, TickTimer);
        _anchor = null;
        _bubble = -1;
        if (_hwnd != 0) ShowWindow(_hwnd, 0);
    }

    /// <summary>Rebuilds and repositions the card when a reading, setting or theme arrived while it is open.</summary>
    public void RefreshIfVisible()
    {
        if (_anchor == null || !Visible) return;
        if (!_anchor.Visible || _anchor.VisibleBubble(_bubble) == null) { Hide(); return; }
        PlaceAndPaint();
    }

    void PlaceAndPaint()
    {
        if (_anchor is not { } anchor || _monitor is not { } mon) return;
        _scale = Math.Max(0.5f, GetDpiForWindow(anchor.Hwnd) / 96f);
        _w = (int)MathF.Round(W * _scale);
        _h = (int)MathF.Round(H * _scale);
        var bubble = anchor.BubbleRect(_bubble);
        var glass = anchor.Glass;
        var work = new ScreenRect(mon.WorkLeft, mon.WorkTop, mon.WorkRight, mon.WorkBottom);
        int gap = (int)MathF.Round(8f * _scale);
        int x = bubble.L + (bubble.Width - _w) / 2;
        x = Math.Clamp(x, work.L + gap, Math.Max(work.L + gap, work.R - _w - gap));
        int y = glass.T - _h - gap;
        if (y < work.T + 4) y = glass.B + gap;
        SetWindowPos(_hwnd, (nint)(-1), x, y, _w, _h, SWP_NOACTIVATE | SWP_NOOWNERZORDER);
        int corner = Math.Max(4, (int)MathF.Round(24f * _scale));
        nint region = CreateRoundRectRgn(0, 0, _w + 1, _h + 1, corner * 2, corner * 2);
        if (region != 0) SetWindowRgn(_hwnd, region, 1);
        _painter.Resize(_w, _h, _scale);
        Redraw();
    }

    void Redraw()
    {
        if (_hwnd != 0) RedrawWindow(_hwnd, null, 0, RDW_INVALIDATE | RDW_ERASE | RDW_ALLCHILDREN);
    }

    // ---------------------------------------------------------------- content

    static string ProviderName(Provider p) => p switch { Provider.Claude => "Claude", Provider.Codex => "Codex", _ => "OpenCode" };

    static string StatusLine(Reading r, TrackerConfig cfg) => r.State switch
    {
        ReadState.Loading => "Reading usage…",
        ReadState.SignedOut => "Not signed in · open UsageBubbles",
        ReadState.NoPlan => "No OpenCode Go plan",
        ReadState.NotInstalled => (cfg.Provider == Provider.Claude ? "Claude Code" : cfg.Provider.ToString()) + " not installed",
        _ => "Couldn't read usage · retrying soon"
    };

    /// <summary>"3 days 2 hours 5 minutes remaining", omitting zero parts; the words the user asked for.</summary>
    public static string Remaining(TimeSpan left, out bool resetsNow)
    {
        resetsNow = left <= TimeSpan.Zero;
        if (resetsNow) return "resetting now";
        var parts = RemainingParts(left);
        return parts.Count == 0 ? "less than a minute remaining" : string.Join(" ", parts.Select(p => $"{p.Value} {p.Unit}")) + " remaining";
    }

    static List<(int Value, string Unit)> RemainingParts(TimeSpan left)
    {
        var parts = new List<(int, string)>(3);
        if (left.Days > 0) parts.Add((left.Days, left.Days == 1 ? "day" : "days"));
        if (left.Hours > 0) parts.Add((left.Hours, left.Hours == 1 ? "hour" : "hours"));
        if (left.Minutes > 0) parts.Add((left.Minutes, left.Minutes == 1 ? "minute" : "minutes"));
        return parts;
    }

    static double WindowSeconds(string label) => label switch
    {
        "Weekly" => 7 * 86400.0,
        "5-hour" => 5 * 3600.0,
        "Monthly" => 30 * 86400.0,
        _ => 86400.0
    };

    static uint Mix(uint a, uint b, float t)
    {
        uint Ch(int shift)
        {
            float x = (a >> shift) & 0xFF, y = (b >> shift) & 0xFF;
            return (uint)Math.Clamp((int)(x + (y - x) * t + 0.5f), 0, 255);
        }
        return Ch(16) << 16 | Ch(8) << 8 | Ch(0);
    }

    /// <summary>Opaque colours for the card, derived from the flyout palette and the level colours of UsageBubbles.</summary>
    readonly record struct CardColors(uint Card, uint Well, uint Ink, uint Ink2, uint Soft, uint Faint, uint Line, uint Track, uint DialRing);

    CardColors Colors(PanelPalette c, bool dark)
    {
        uint card = dark ? c.Back : c.Card;
        return new CardColors(
            Card: card,
            Well: c.Well,
            Ink: c.Ink,
            Ink2: Mix(c.Soft, c.Ink, 0.56f),
            Soft: c.Soft,
            Faint: Mix(c.Soft, card, 0.32f),
            Line: c.Line,
            Track: Mix(card, c.Ink, dark ? 0.10f : 0.08f),
            DialRing: Mix(c.Well, c.Soft, dark ? 0.45f : 0.40f));
    }

    uint Level(Settings s, int percent)
    {
        uint col = Renderer.LevelColor(s, percent >= s.RedFrom ? 2 : percent >= s.OrangeFrom ? 1 : 0, PluginApp.Look.Dark);
        return PluginApp.Look.Dark ? Renderer.Lighter(col) : col;
    }

    // ---------------------------------------------------------------- painting

    void Paint(nint dc)
    {
        if (_anchor is not { } anchor) return;
        var c = Colors(PanelPalette.From(PluginApp.Look), PluginApp.Look.Dark);
        var p = _painter;
        p.Begin(c.Card);
        p.BoxBorder(0.5f, 0.5f, W - 1f, H - 1f, 24f, c.Card, c.Line);
        if (anchor.VisibleBubble(_bubble) is { } b) DrawCard(p, b, c);
        p.End();
        BitBlt(dc, 0, 0, _w, _h, p.Dc, 0, 0, SRCCOPY);
    }

    void DrawCard(PanelPainter p, BubbleState b, CardColors c)
    {
        var s = PluginApp.Settings;
        var now = DateTimeOffset.UtcNow;
        var cfg = b.Tracker.Config;
        var r = b.Tracker.Source.Current;
        bool dark = PluginApp.Look.Dark;

        var month = r.Month?.At(now);
        var week = r.Week?.At(now);
        var five = r.Five?.At(now);
        var limits = new List<(string Label, Limit Value)>(3);
        if (month is { } mo) limits.Add(("Monthly", mo));
        if (week is { } we) limits.Add(("Weekly", we));
        if (five is { } fi) limits.Add(("5-hour", fi));

        // centered header: provider logo + account name
        string name = cfg.Name.Length > 0 ? cfg.Name : ProviderName(cfg.Provider);
        const float nameSize = 16f;
        float nameW = p.Measure(name, nameSize, 600, false);
        float total = 26f + 9f + nameW;
        float hx = Cx - total / 2f;
        p.Logo(hx + 13f, 29f, 13f, cfg.Provider, dark);
        p.FontRun(name, hx + 35f, 29f, nameSize, 600, false, c.Ink);
        if (limits.Count > 0 && r.State != ReadState.Ok)
            p.Small("Retrying…", W - Pad - 70f, 29f, 70f, c.Soft, Align.Right);

        if (limits.Count == 0)
        {
            p.Text(StatusLine(r, cfg), Pad, Cx, W - 2 * Pad, c.Soft, Align.Centre);
            return;
        }

        var (plabel, primary) = limits[0];
        uint pcol = Level(s, primary.Shown);
        double pfrac = 0;
        if (primary.Reset is { } preset) pfrac = Math.Clamp((preset - now).TotalSeconds / WindowSeconds(plabel), 0.0, 1.0);
        bool single = limits.Count == 1;

        if (single)
        {
            // ---- Orbit, one limit: balanced hero (dial left, metric right), centered reset block below
            const float heroCy = 115f, leftCx = 76f, rightCx = 196f;
            p.Clock(leftCx, heroCy, 54f, now, primary.Reset, pfrac, pcol, c.Ink, c.Well, c.DialRing);
            Center(p, plabel.ToUpperInvariant(), rightCx, 80f, 10f, 700, false, c.Faint);
            Center(p, $"{primary.Shown}%", rightCx, 114f, 62f, 700, true, pcol);
            Bar(p, rightCx, 143f, 104f, 6f, primary.Shown, pcol, c.Track);

            if (primary.Reset is { } reset1)
            {
                Center(p, "RESETS", Cx, 195f, 10f, 700, false, c.Faint);
                Center(p, $"{Renderer.Day(reset1)} {Renderer.Time(reset1)}", Cx, 222f, 32f, 700, true, c.Ink);
                RemainingLine(p, Cx, true, 0f, 246f, reset1 - now, 13.5f, 12.5f, 12f, c);
            }
            return;
        }

        // ---- Orbit, two limits: balanced hero above, centered reset, compact centered second-limit row at the bottom
        const float hCy = 89f, hLeft = 76f, hRight = 196f;
        p.Clock(hLeft, hCy, 37f, now, primary.Reset, pfrac, pcol, c.Ink, c.Well, c.DialRing);
        Center(p, plabel.ToUpperInvariant(), hRight, 65f, 10f, 700, false, c.Faint);
        Center(p, $"{primary.Shown}%", hRight, 91f, 46f, 700, true, pcol);
        Bar(p, hRight, 112f, 86f, 5f, primary.Shown, pcol, c.Track);

        if (primary.Reset is { } reset2)
        {
            Center(p, "RESETS", Cx, 145f, 10f, 700, false, c.Faint);
            Center(p, $"{Renderer.Day(reset2)} {Renderer.Time(reset2)}", Cx, 163f, 25f, 700, true, c.Ink);
            RemainingLine(p, Cx, true, 0f, 185f, reset2 - now, 12.5f, 12f, 11.5f, c);
        }

        // divider above the secondary limit
        p.Line(Pad, 199f, W - 2 * Pad, c.Line);

        var (slabel, second) = limits[1];
        uint scol = Level(s, second.Shown);
        float row1Y = 215f;
        string sl = slabel.ToUpperInvariant(), sp = $"{second.Shown}%", dot = "·";
        string? sd = second.Reset is { } sreset ? $"Resets {Renderer.Day(sreset)} {Renderer.Time(sreset)}" : null;
        float w1 = p.Measure(sl, 10f, 700, false), w2 = p.Measure(sp, 15f, 700, true), w3 = p.Measure(dot, 12f, 400, false);
        float w4 = sd != null ? p.Measure(sd, 15f, 700, true) : 0f;
        float rowW = w1 + 6f + w2 + 6f + w3 + (sd != null ? 6f + w4 : 0f);
        float x = Cx - rowW / 2f;
        p.FontRun(sl, x, row1Y, 10f, 700, false, c.Faint); x += w1 + 6f;
        p.FontRun(sp, x, row1Y, 15f, 700, true, scol); x += w2 + 6f;
        p.FontRun(dot, x, row1Y, 12f, 400, false, c.Faint); x += w3;
        if (sd != null) { x += 6f; p.FontRun(sd, x, row1Y, 15f, 700, true, c.Ink); }

        if (second.Reset is { } sreset2)
        {
            // second line: mini ticking clock + remaining time, centered as one group
            const float row2Y = 241f, clockR = 11f, gap = 7f;
            float rw = RemainingWidth(p, sreset2 - now, 12f, 11.5f, 11f);
            float bx = Cx - (clockR * 2f + gap + rw) / 2f;
            double sfrac = Math.Clamp((sreset2 - now).TotalSeconds / WindowSeconds(slabel), 0.0, 1.0);
            p.Clock(bx + clockR, row2Y, clockR, now, sreset2, sfrac, scol, c.Ink, c.Well, c.DialRing);
            RemainingLine(p, 0f, false, bx + clockR * 2f + gap, row2Y, sreset2 - now, 12f, 11.5f, 11f, c);
        }
    }

    static void Center(PanelPainter p, string text, float cx, float cy, float size, int weight, bool display, uint color)
    {
        float w = p.Measure(text, size, weight, display);
        p.FontRun(text, cx - w / 2f, cy, size, weight, display, color);
    }

    static void Bar(PanelPainter p, float cx, float top, float w, float h, int percent, uint color, uint track)
    {
        p.Box(cx - w / 2f, top, w, h, h / 2f, track);
        float fill = w * Math.Clamp(percent, 0, 100) / 100f;
        if (fill > 0.5f) p.Box(cx - w / 2f, top, Math.Min(w, Math.Max(h, fill)), h, h / 2f, color);
    }

    // A countdown is a row of mixed-font runs: numbers in the display face and full ink, units in heavier secondary ink,
    // "remaining" in soft muted text. Widths are measured so the row can be centered as one line or placed after the mini clock.
    readonly record struct Run(string Text, float Width, float Size, int Weight, bool Display, uint Color);

    List<Run> RemainingRuns(PanelPainter p, TimeSpan left, float numSize, float unitSize, float tailSize, CardColors c)
    {
        var list = new List<Run>(9);
        void Add(string text, float size, int weight, bool display, uint color)
        {
            if (text.Length == 0) return;
            list.Add(new Run(text, p.Measure(text, size, weight, display), size, weight, display, color));
        }
        if (left <= TimeSpan.Zero)
        {
            Add("resetting now", unitSize, 500, false, c.Soft);
            return list;
        }
        var parts = RemainingParts(left);
        if (parts.Count == 0)
        {
            Add("less than a minute remaining", unitSize, 500, false, c.Soft);
            return list;
        }
        for (int i = 0; i < parts.Count; i++)
        {
            var (value, unit) = parts[i];
            Add(value.ToString(), numSize, 700, true, c.Ink);
            Add($" {unit} ", unitSize, 600, false, c.Ink2);
        }
        Add("remaining", tailSize, 500, false, c.Soft);
        return list;
    }

    float RemainingWidth(PanelPainter p, TimeSpan left, float numSize, float unitSize, float tailSize)
    {
        float sum = 0;
        foreach (var run in RemainingRuns(p, left, numSize, unitSize, tailSize, default)) sum += run.Width;
        return sum;
    }

    void RemainingLine(PanelPainter p, float cx, bool centered, float x, float y, TimeSpan left, float numSize, float unitSize, float tailSize, CardColors c)
    {
        var runs = RemainingRuns(p, left, numSize, unitSize, tailSize, c);
        float total = 0;
        foreach (var run in runs) total += run.Width;
        float at = centered ? cx - total / 2f : x;
        foreach (var run in runs)
        {
            p.FontRun(run.Text, at, y, run.Size, run.Weight, run.Display, run.Color);
            at += run.Width;
        }
    }

    // ---------------------------------------------------------------- window messages

    [UnmanagedCallersOnly]
    static nint Proc(nint h, uint msg, nint w, nint l)
    {
        var me = _self;
        if (me == null || me._hwnd != h) return DefWindowProc(h, msg, w, l);
        switch (msg)
        {
            case WM_MOUSEACTIVATE:
                return MA_NOACTIVATE;
            case WM_ERASEBKGND:
                return 1;
            case WM_PAINT:
                var ps = new PAINTSTRUCT();
                nint dc = BeginPaint(h, &ps);
                if (dc != 0)
                {
                    me.Paint(dc);
                    EndPaint(h, &ps);
                }
                return 0;
            case WM_TIMER:
                if (w == TickTimer && me._anchor != null && me.Visible) me.Redraw();
                return 0;
            case WM_SETTINGCHANGE:
            case WM_THEMECHANGED:
                me.Redraw();
                return 0;
        }
        return DefWindowProc(h, msg, w, l);
    }

    public void Dispose()
    {
        if (_self == this) _self = null;
        if (_hwnd != 0) KillTimer(_hwnd, TickTimer);
        _anchor = null;
        _painter.Free();
        if (_hwnd != 0) DestroyWindow(_hwnd);
        _hwnd = 0;
    }
}
