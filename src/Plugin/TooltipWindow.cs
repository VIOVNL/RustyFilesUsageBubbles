using System.Runtime.InteropServices;
using static UsageBubbles.Native;

namespace UsageBubbles;

/// <summary>
/// The compact custom hover card for one bubble. Rounded, themed like the settings flyout. Header: provider logo and account name.
/// Each limit the account actually has gets a title row (label left, coloured percentage under it, "Resets date time" in bold on
/// the right) and a detail row: a cute analog clock ticking to the reset, followed by the time left in plain words
/// ("3 days 2 hours 5 minutes remaining"). Never takes focus.
/// </summary>
sealed unsafe class TooltipWindow : IDisposable
{
    const string ClassName = "RustyFilesUsageBubblesTip";
    const float W = 332f, Pad = 12f, LogoR = 10f, HeaderX = Pad + LogoR * 2f + 8f, ValueX = Pad + 48f;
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
        float logicalH = Layout(anchor, _bubble, null, default);
        _w = (int)MathF.Round(W * _scale);
        _h = Math.Max((int)MathF.Round(22 * _scale), (int)MathF.Round(logicalH * _scale));
        var bubble = anchor.BubbleRect(_bubble);
        var glass = anchor.Glass;
        var work = new ScreenRect(mon.WorkLeft, mon.WorkTop, mon.WorkRight, mon.WorkBottom);
        int gap = (int)MathF.Round(8f * _scale);
        int x = bubble.L + (bubble.Width - _w) / 2;
        x = Math.Clamp(x, work.L + gap, Math.Max(work.L + gap, work.R - _w - gap));
        int y = glass.T - _h - gap;
        if (y < work.T + 4) y = glass.B + gap;
        SetWindowPos(_hwnd, (nint)(-1), x, y, _w, _h, SWP_NOACTIVATE | SWP_NOOWNERZORDER);
        int corner = Math.Max(4, (int)MathF.Round(10f * _scale));
        nint region = CreateRoundRectRgn(0, 0, _w + 1, _h + 1, corner * 2, corner * 2);
        if (region != 0) SetWindowRgn(_hwnd, region, 1);
        _painter.Resize(_w, _h, _scale);
        Redraw();
    }

    void Redraw()
    {
        if (_hwnd != 0) RedrawWindow(_hwnd, null, 0, RDW_INVALIDATE | RDW_ERASE | RDW_ALLCHILDREN);
    }

    // ---------------------------------------------------------------- content and painting

    static string ProviderName(Provider p) => p switch { Provider.Claude => "Claude", Provider.Codex => "Codex", _ => "OpenCode" };

    static string StatusLine(Reading r, TrackerConfig cfg) => r.State switch
    {
        ReadState.Loading => "Reading usage…",
        ReadState.SignedOut => "Not signed in · sign in via UsageBubbles",
        ReadState.NoPlan => "No OpenCode Go plan",
        ReadState.NotInstalled => (cfg.Provider == Provider.Claude ? "Claude Code" : cfg.Provider.ToString()) + " not installed",
        _ => "Couldn't read usage · retrying soon"
    };

    /// <summary>"3 days 2 hours 5 minutes remaining", omitting zero parts; the words the user asked for.</summary>
    public static string Remaining(TimeSpan left, out bool resetsNow)
    {
        resetsNow = left <= TimeSpan.Zero;
        if (resetsNow) return "resetting now";
        var parts = new List<string>(3);
        if (left.Days > 0) parts.Add(left.Days == 1 ? "1 day" : $"{left.Days} days");
        if (left.Hours > 0) parts.Add(left.Hours == 1 ? "1 hour" : $"{left.Hours} hours");
        if (left.Minutes > 0) parts.Add(left.Minutes == 1 ? "1 minute" : $"{left.Minutes} minutes");
        return parts.Count == 0 ? "less than a minute remaining" : string.Join(" ", parts) + " remaining";
    }

    /// <summary>One pass that either measures (painter null) or draws. Returns the logical height consumed.</summary>
    float Layout(IslandWindow anchor, int bubble, PanelPainter? p, PanelPalette c)
    {
        var b = anchor.VisibleBubble(bubble);
        if (b == null) return 22f;
        var s = PluginApp.Settings;
        var now = DateTimeOffset.UtcNow;
        var cfg = b.Tracker.Config;
        var r = b.Tracker.Source.Current;
        float y = 10f;

        var month = r.Month?.At(now);
        var week = r.Week?.At(now);
        var five = r.Five?.At(now);
        int count = (month != null ? 1 : 0) + (week != null ? 1 : 0) + (five != null ? 1 : 0);
        bool hasLimits = count > 0;

        // header: provider logo and account name; "Retrying…" only while a previous reading is refreshed after a failure
        if (p != null)
        {
            p.Logo(Pad + LogoR, y + 11, LogoR, cfg.Provider, PluginApp.Look.Dark);
            p.Strong(cfg.Name.Length > 0 ? cfg.Name : ProviderName(cfg.Provider), HeaderX, y + 11, W - HeaderX - Pad - 58, c.Ink);
            if (hasLimits && r.State != ReadState.Ok) p.Small("Retrying…", HeaderX, y + 11, W - HeaderX - Pad, c.Soft, Align.Right);
        }
        y += 22f + 6f;

        if (!hasLimits)
        {
            p?.Small(StatusLine(r, cfg), Pad, y + 8, W - 2 * Pad, c.Soft);
            return y + 16f + 10f;
        }

        int drawn = 0;
        if (month is { } mo) { Limit("Monthly", mo); drawn++; }
        if (week is { } we) { Limit("Weekly", we); drawn++; }
        if (five is { } fi) { Limit("5-hour", fi); drawn++; }
        return y + 8f;

        void Limit(string label, Limit l)
        {
            float top = y;
            // row 1: label + coloured percentage on the left, "Resets date time" in bold ink on the right
            if (p != null)
            {
                p.Small(label, Pad, top + 9, 44, c.Soft);
                int percent = l.Shown;
                uint col = Renderer.LevelColor(s, percent >= s.RedFrom ? 2 : percent >= s.OrangeFrom ? 1 : 0, PluginApp.Look.Dark);
                if (PluginApp.Look.Dark) col = Renderer.Lighter(col);
                p.Strong($"{percent}%", ValueX, top + 9, 44, col);

                if (l.Reset is { } reset)
                {
                    float dateX = W - Pad - 104f, resetsX = dateX - 42f;
                    p.Small("Resets", resetsX, top + 9, 42, c.Soft, Align.Right);
                    p.Strong($"{Renderer.Day(reset)} {Renderer.Time(reset)}", dateX, top + 9, 104, c.Ink, Align.Right);

                    // row 2: the ticking clock and the remaining time in plain words, with the full width so nothing clips
                    double windowSeconds = label switch { "Weekly" => 7 * 86400.0, "5-hour" => 5 * 3600.0, "Monthly" => 30 * 86400.0, _ => 86400.0 };
                    double frac = Math.Clamp((reset - now).TotalSeconds / windowSeconds, 0.0, 1.0);
                    p.Clock(Pad + 9f, top + 27f, 8.5f, now, reset, frac, col, c.Ink, c.Well, c.Soft);
                    string left = Remaining(reset - now, out bool resetsNow);
                    p.Small(left, Pad + 25f, top + 27f, W - Pad - 25f - Pad, resetsNow ? c.Ink : c.Soft);
                    y = top + 36f;
                }
                else
                {
                    y = top + 20f;
                }
            }
            else
            {
                y = top + (l.Reset != null ? 36f : 20f);
            }
            if (drawn + 1 < count) y += 8f;
        }
    }

    void Paint(nint dc)
    {
        if (_anchor is not { } anchor) return;
        var c = PanelPalette.From(PluginApp.Look);
        var p = _painter;
        float logicalH = _h / _scale;
        p.Begin(c.Card);
        p.BoxBorder(0.5f, 0.5f, W - 1f, logicalH - 1f, 10f, c.Card, c.Line);
        Layout(anchor, _bubble, p, c);
        p.End();
        BitBlt(dc, 0, 0, _w, _h, p.Dc, 0, 0, SRCCOPY);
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
                if (w == TickTimer && me._anchor != null && me.Visible)
                {
                    float lh = me.Layout(me._anchor, me._bubble, null, default);
                    int nh = Math.Max((int)MathF.Round(22 * me._scale), (int)MathF.Round(lh * me._scale));
                    if (nh != me._h) me.PlaceAndPaint();
                    else me.Redraw();
                }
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
