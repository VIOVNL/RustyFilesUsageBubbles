using System.Runtime.InteropServices;
using static UsageBubbles.Native;

namespace UsageBubbles;

/// <summary>
/// The compact custom hover card for one bubble. Replaces the stock Windows tooltip with a rounded, themed card matching the
/// settings flyout: provider logo, account name, coloured percentages, compact reset times, and a last-read/retry footer. Never
/// takes focus, and shows only the account whose bubble the pointer is resting on.
/// </summary>
sealed unsafe class TooltipWindow : IDisposable
{
    const string ClassName = "RustyFilesUsageBubblesTip";
    const float W = 330f, Pad = 12f, LogoR = 10f, Indent = Pad + 28f;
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
    }

    public void HideFor(IslandWindow anchor)
    {
        if (_anchor == anchor) Hide();
    }

    public void Hide()
    {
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
        int corner = Math.Max(4, (int)MathF.Round(9f * _scale));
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

    static string StatusLine(Reading r, TrackerConfig cfg)
    {
        string program = cfg.Provider == Provider.Claude ? "Claude Code" : cfg.Provider.ToString();
        return r.State switch
        {
            ReadState.Loading => "Reading usage…",
            ReadState.SignedOut => "Not signed in. Sign in with UsageBubbles, then refresh.",
            ReadState.NoPlan => "This account has no OpenCode Go plan, so there is no limit to show.",
            ReadState.NotInstalled => $"{program} is not installed on this PC.",
            _ when cfg.Provider == Provider.OpenCode => "Couldn't read usage from OpenCode. Trying again soon.",
            _ => $"Couldn't read usage from {program}. Trying again soon."
        };
    }

    static string Wait(TimeSpan left)
    {
        if (left <= TimeSpan.Zero) return "now";
        return left.Days > 0 ? $"{left.Days} d {left.Hours} h" : $"{left.Hours} h {left.Minutes} min";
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

        // header: provider logo badge and account name
        if (p != null)
        {
            p.Logo(Pad + LogoR, y + 12, LogoR, cfg.Provider, PluginApp.Look.Dark);
            p.Strong(cfg.Name.Length > 0 ? cfg.Name : ProviderName(cfg.Provider), Indent, y + 12, W - Indent - Pad, c.Ink);
        }
        y += 24f;

        var month = r.Month?.At(now);
        var week = r.Week?.At(now);
        var five = r.Five?.At(now);
        bool hasLimits = month != null || week != null || five != null;
        if (!hasLimits)
        {
            p?.Small(StatusLine(r, cfg), Indent, y + 9, W - Indent - Pad, c.Soft);
            y += 18f;
        }
        else
        {
            if (month != null) { Row("Monthly", month, ""); y += 18f; }
            Row("Weekly", week, "No weekly limit"); y += 18f;
            Row("5-hour", five, "No 5-hour limit"); y += 18f;
        }

        bool footerLeft = hasLimits && r.State != ReadState.Ok;
        bool footerRight = r.ReadAt != default;
        if (footerLeft || footerRight)
        {
            p?.Small(footerRight ? $"Last read {Renderer.Time(r.ReadAt)}" : "", Indent, y + 8, W - Indent - Pad, c.Soft, Align.Right);
            if (footerLeft) p?.Small("Retrying…", Indent, y + 8, W - Indent - Pad, c.Soft);
            y += 16f;
        }
        return y + 8f;

        void Row(string label, Limit? limit, string none)
        {
            if (p == null) return;
            float valueX = Indent + 48f, infoX = Indent + 92f;
            p.Small(label, Indent, y + 9, 44, c.Soft);
            if (limit is { } l)
            {
                int percent = l.Shown;
                uint col = Renderer.LevelColor(s, percent >= s.RedFrom ? 2 : percent >= s.OrangeFrom ? 1 : 0, PluginApp.Look.Dark);
                if (PluginApp.Look.Dark) col = Renderer.Lighter(col);
                p.Strong($"{percent}%", valueX, y + 9, 40, col);
                if (l.Reset is { } reset)
                    p.Small($"{Renderer.Day(reset)} {Renderer.Time(reset)} · {Wait(reset - now)}", infoX, y + 9, W - infoX - Pad, c.Soft);
            }
            else
            {
                p.Small(none, valueX, y + 9, W - valueX - Pad, c.Soft);
            }
        }
    }

    void Paint(nint dc)
    {
        if (_anchor is not { } anchor) return;
        var c = PanelPalette.From(PluginApp.Look);
        var p = _painter;
        float logicalH = _h / _scale;
        p.Begin(c.Card);
        p.BoxBorder(0.5f, 0.5f, W - 1f, logicalH - 1f, 9f, c.Card, c.Line);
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
        _anchor = null;
        _painter.Free();
        if (_hwnd != 0) DestroyWindow(_hwnd);
        _hwnd = 0;
    }
}
