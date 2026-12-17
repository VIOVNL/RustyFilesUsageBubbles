using System.Runtime.InteropServices;
using static UsageBubbles.Native;

namespace UsageBubbles;

/// <summary>The colours of the settings flyout as 0xRRGGBB.</summary>
readonly record struct PanelPalette(uint Back, uint Card, uint Line, uint Ink, uint Soft, uint Well, uint Pick, uint Accent, uint OnAccent)
{
    public static PanelPalette From(RustyLook look)
    {
        if (look.Dark)
        {
            if (look.FollowsAppTheme && look.FillRgb == 0) return new(0x0A0A0A, 0x161616, 0x2E2E2E, 0xF5F5F7, 0xA5A5AC, 0x000000, 0x262626, 0x4C8DF6, 0xFFFFFF);
            return new(0x1E1E20, 0x28282B, 0x3A3A3E, 0xF5F5F7, 0xA5A5AC, 0x151517, 0x3E3E42, 0x4C8DF6, 0xFFFFFF);
        }
        return new(0xF4F4F6, 0xFFFFFF, 0xDCDCE0, 0x1A1A1A, 0x5F5F66, 0xE8E8EC, 0xFFFFFF, 0x0067C0, 0xFFFFFF);
    }
}

/// <summary>
/// The UsageBubbles settings flyout that grows above the island: every UsageBubbles setting (5-hour limit, accounts shown on the
/// island, update interval, bubble theme, colour thresholds and colours, start-up) without leaving the Dock.
/// </summary>
sealed unsafe class SettingsPanel
{
    const string ClassName = "RustyFilesUsageBubblesPanel";
    const float W = 392, M = 14, CW = W - 2 * M; // logical px at 100 %
    const float BarX = M + 20, BarW = CW - 40, BarH = 24;
    const float FixedNoAccounts = 744f; // everything above and below the accounts card, checked against the layout below

    enum Act { Close, ToggleFive, ToggleSwap, Account, Less, More, Refresh, OpenUsage, ThemeChoice, Material, Reset, Swatch, Handle1, Handle2, Startup }
    readonly record struct Hit(Act Act, int Arg, float X, float Y, float W, float H)
    {
        public bool Has(float x, float y) => x >= X && x < X + W && y >= Y && y < Y + H;
    }

    static bool _registered;
    static SettingsPanel? _open;

    nint _hwnd;
    IslandWindow _anchor;
    MonitorInfo2 _monitor;
    float _scale = 1f;
    int _w, _h, _panelLogical;
    float _maxLogical;
    int _rowsShown, _moreAccounts;
    readonly List<Hit> _hits = [];
    readonly PanelPainter _painter = new();
    int _hotAct = -1, _hotArg = -1, _drag = -1;
    bool _modal;
    static readonly uint[] Custom = new uint[16];

    static readonly string[] MaterialOpts = ["", "mica", "micaalt", "acrylic", "glass", "solid"];
    static readonly string[] MaterialLabels = ["RustyFiles", "Mica", "Mica Alt", "Acrylic", "Glass", "Solid"];

    static int MaterialIndex(string? opt) => Array.FindIndex(MaterialOpts, o => o.Equals(opt ?? "", StringComparison.OrdinalIgnoreCase));

    public static bool IsOpenFor(IslandWindow island) => _open != null && _open._anchor == island;

    bool IsHot(Act a, int arg = -1) => _hotAct == (int)a && (arg < 0 || _hotArg == arg);

    public static void Toggle(IslandWindow anchor, MonitorInfo2 monitor)
    {
        if (_open != null && _open._anchor == anchor)
        {
            _open.Close();
            return;
        }
        _open?.Close();
        var panel = new SettingsPanel(anchor, monitor);
        if (panel._hwnd == 0) return;
        _open = panel;
        panel.Show();
    }

    public static void CloseOpen()
    {
        _open?.Close();
    }

    public static void CloseIfOn(string device)
    {
        if (_open != null && _open._monitor.Device == device) _open.Close();
    }

    public static void Invalidate()
    {
        if (_open is { } p) p.Redraw();
    }

    SettingsPanel(IslandWindow anchor, MonitorInfo2 monitor)
    {
        _anchor = anchor;
        _monitor = monitor;
        if (!_registered)
        {
            PluginApp.Register(ClassName, &Proc, CS_DROPSHADOW);
            _registered = true;
        }
        _scale = Math.Max(0.5f, GetDpiForWindow(anchor.Hwnd) / 96f);
        if (_scale <= 0.5f) _scale = Math.Max(0.5f, monitor.DpiScale);

        // how much logical height the monitor's work area allows above the island, with a small margin
        var work = new ScreenRect(monitor.WorkLeft, monitor.WorkTop, monitor.WorkRight, monitor.WorkBottom);
        int gap = (int)MathF.Round(10f * _scale);
        _maxLogical = Math.Max(240f, (work.Height - gap - 16) / _scale);
        BuildLayout();

        int w = (int)MathF.Round(W * _scale), h = (int)MathF.Round(_panelLogical * _scale);
        h = Math.Min(h, work.Height - 8);
        _w = w;
        _h = h;
        var glass = anchor.Glass;
        int x = glass.L + (glass.Width - w) / 2;
        x = Math.Clamp(x, work.L + 4, Math.Max(work.L + 4, work.R - w - 4));
        int y = glass.T - h - gap;
        y = Math.Max(work.T + 4, y);

        const uint ex = WS_EX_TOPMOST | WS_EX_TOOLWINDOW;
        _hwnd = CreateWindowEx(ex, ClassName, "Usage Bubbles settings", WS_POPUP, x, y, w, h, 0, 0, PluginApp.Instance, 0);
        if (_hwnd == 0) return;
        uint dark = PluginApp.Look.Dark ? 1u : 0u;
        DwmSetWindowAttribute(_hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, &dark, sizeof(uint));
        uint round = DWMWCP_ROUND;
        DwmSetWindowAttribute(_hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, &round, sizeof(uint));
        int corner = Math.Max(4, (int)MathF.Round(10f * _scale));
        nint region = CreateRoundRectRgn(0, 0, _w + 1, _h + 1, corner * 2, corner * 2);
        if (region != 0) SetWindowRgn(_hwnd, region, 1);
        _painter.Resize(_w, _h, _scale);
    }

    void Show()
    {
        if (_hwnd == 0) return;
        ShowWindow(_hwnd, SW_SHOWNORMAL);
        SetForegroundWindow(_hwnd);
        SetFocus(_hwnd);
        Redraw();
    }

    void Close()
    {
        if (_hwnd == 0) return;
        nint h = _hwnd;
        _hwnd = 0;
        if (_open == this) _open = null;
        _painter.Free();
        DestroyWindow(h);
    }

    // ---------------------------------------------------------------- layout and painting

    void BuildLayout()
    {
        _hits.Clear();
        _hits.Add(new Hit(Act.Close, 0, W - M - 30, 16, 30, 30));
        float y = 64f;
        // Show the 5-hour limit card
        _hits.Add(new Hit(Act.ToggleFive, 0, M, y, CW, 58));
        y += 58 + 8;
        // Swap the 5-hour and weekly limits card
        _hits.Add(new Hit(Act.ToggleSwap, 0, M, y, CW, 58));
        y += 58 + 8;

        // Accounts card
        float accY = y;
        int n = PluginApp.Trackers.Count;
        float baseCard = 44f;
        int maxRows = Math.Max(1, (int)MathF.Floor((_maxLogical - 8 - FixedNoAccounts - baseCard) / 40f));
        _rowsShown = n == 0 ? 0 : Math.Min(n, maxRows);
        _moreAccounts = n - _rowsShown;
        float accH = baseCard + (n == 0 ? 48 : _rowsShown * 40 + (_moreAccounts > 0 ? 28 : 0));
        for (int i = 0; i < _rowsShown; i++)
            _hits.Add(new Hit(Act.Account, PluginApp.Trackers[i].Index, M, accY + 36 + i * 40, CW, 40));
        y = accY + accH + 8;

        // Updates card
        float upY = y;
        float stepX = W - M - 16 - 112;
        _hits.Add(new Hit(Act.Less, 0, stepX, upY + 10, 28, 28));
        _hits.Add(new Hit(Act.More, 0, stepX + 84, upY + 10, 28, 28));
        _hits.Add(new Hit(Act.Refresh, 0, M + 16, upY + 52, 112, 28));
        if (PluginApp.HasUsageBubbles) _hits.Add(new Hit(Act.OpenUsage, 0, W - M - 16 - 150, upY + 52, 150, 28));
        y += 88 + 8;

        // Theme card
        float thY = y;
        float segW = CW - 32;
        for (int i = 0; i < 3; i++)
            _hits.Add(new Hit(Act.ThemeChoice, i, M + 16 + i * segW / 3, thY + 40, segW / 3, 34));
        y += 86 + 8;

        // Island background material card: two rows of three chips (follow RustyFiles, or force one material)
        float matY = y;
        float chipW = (CW - 32 - 12) / 3f;
        for (int i = 0; i < 6; i++)
        {
            int row = i / 3, col = i % 3;
            _hits.Add(new Hit(Act.Material, i, M + 16 + col * (chipW + 6), matY + 38 + row * 32, chipW, 28));
        }
        y += 108 + 8;

        // Colours card
        float colY = y, barY = colY + 44;
        var s = PluginApp.Settings;
        float a = BarX + BarW * s.OrangeFrom / 100f, b = BarX + BarW * s.RedFrom / 100f;
        _hits.Add(new Hit(Act.Reset, 0, W - M - 16 - 58, colY + 6, 58, 24));
        _hits.Add(new Hit(Act.Swatch, 0, BarX, barY, a - BarX, BarH));
        _hits.Add(new Hit(Act.Swatch, 1, a, barY, b - a, BarH));
        _hits.Add(new Hit(Act.Swatch, 2, b, barY, BarX + BarW - b, BarH));
        _hits.Add(new Hit(Act.Handle1, 0, a - 10, barY - 8, 20, BarH + 16));
        _hits.Add(new Hit(Act.Handle2, 0, b - 10, barY - 8, 20, BarH + 16));
        y += 118 + 8;

        // Startup card
        _hits.Add(new Hit(Act.Startup, 0, M, y, CW, 58));
        y += 58 + 10;
        y += 40; // footer
        _panelLogical = (int)MathF.Ceiling(y);
    }

    void Paint(nint dc)
    {
        var s = PluginApp.Settings;
        var c = PanelPalette.From(PluginApp.Look);
        BuildLayout();
        var p = _painter;
        p.Begin(c.Back);

        // title
        p.Title("Usage Bubbles", M + 4, 28, 280, c.Ink);
        p.Small("RustyFiles dock plugin", M + 4, 50, 260, c.Soft);
        // close button
        bool closeHot = IsHot(Act.Close);
        float cx = W - M - 30, cy = 16;
        if (closeHot) p.Box(cx, cy, 30, 30, 8, c.Well);
        p.Strong("×", cx, cy + 15, 30, closeHot ? c.Ink : c.Soft, Align.Centre);

        float y = 64f;
        // ---- 5-hour toggle
        Card(p, c, M, y, CW, 58);
        p.Text("Show the 5-hour limit", M + 16, y + 21, 250, c.Ink);
        p.Small("For accounts that have one", M + 16, y + 39, 250, c.Soft);
        Switch(p, c, W - M - 16 - 42, y + 29, s.ShowFiveHour);
        y += 58 + 8;

        // ---- swap the 5-hour and weekly limits
        Card(p, c, M, y, CW, 58);
        p.Text("Swap 5-hour and weekly", M + 16, y + 21, 250, c.Ink);
        p.Small("Put 5-hour in the big circle", M + 16, y + 39, 250, c.Soft);
        Switch(p, c, W - M - 16 - 42, y + 29, s.SwapLimits);
        y += 58 + 8;

        // ---- accounts
        int n = PluginApp.Trackers.Count;
        float accH = 44f + (n == 0 ? 48 : _rowsShown * 40 + (_moreAccounts > 0 ? 28 : 0));
        Card(p, c, M, y, CW, accH);
        p.Strong("Bubbles on the island", M + 16, y + 18, 230, c.Ink);
        if (n > 0)
        {
            int shown = PluginApp.Trackers.Count(t => !PluginApp.Config.IsHidden(t.Config));
            p.Small($"{shown} of {n} shown", M + 16, y + 18, CW - 32, c.Soft, Align.Right);
        }
        if (n == 0)
        {
            p.Small("No accounts yet. Open UsageBubbles and add one; it will", M + 16, y + 50, CW - 32, c.Soft);
            p.Small("appear here automatically.", M + 16, y + 66, CW - 32, c.Soft);
        }
        for (int i = 0; i < _rowsShown; i++)
        {
            var t = PluginApp.Trackers[i];
            float ry = y + 36 + i * 40;
            bool hot = IsHot(Act.Account, t.Index);
            if (hot) p.Box(M + 4, ry, CW - 8, 40, 7, c.Well);
            bool on = !PluginApp.Config.IsHidden(t.Config);
            // provider logo badge (Lobe Icons, the same marks UsageBubbles draws on its bubbles)
            p.Logo(M + 27, ry + 20, 11, t.Config.Provider, PluginApp.Look.Dark);
            p.Text(t.Config.FullName, M + 48, ry + 14, 240, on ? c.Ink : c.Soft);
            p.Small(PluginApp.DescribeShort(t.Source), M + 48, ry + 29, 240, c.Soft);
            Switch(p, c, W - M - 16 - 42, ry + 20, on);
        }
        if (_moreAccounts > 0)
        {
            float my = y + 36 + _rowsShown * 40;
            p.Small($"and {_moreAccounts} more — manage them in UsageBubbles", M + 16, my + 14, CW - 32, c.Soft);
        }
        y += accH + 8;

        // ---- updates
        float upY = y;
        Card(p, c, M, upY, CW, 88);
        p.Text("Update every", M + 16, upY + 24, 160, c.Ink);
        float stepX = W - M - 16 - 112;
        p.Box(stepX, upY + 10, 112, 28, 7, c.Well);
        uint dim = c.Soft;
        // minus
        p.Box(stepX + 11, upY + 24 - 0.8f, 10, 1.6f, 0, s.UpdateSeconds > Intervals[0] ? dim : c.Line);
        // plus
        p.Box(stepX + 93, upY + 24 - 0.8f, 10, 1.6f, 0, c.Soft);
        p.Box(stepX + 98 - 0.8f, upY + 19, 1.6f, 10, 0, c.Soft);
        p.Small(Interval(s.UpdateSeconds), stepX + 28, upY + 24, 56, c.Ink, Align.Centre);
        bool refreshHot = IsHot(Act.Refresh);
        Button(p, c, M + 16, upY + 52, 112, 28, "Refresh now", refreshHot);
        if (PluginApp.HasUsageBubbles)
        {
            bool openHot = IsHot(Act.OpenUsage);
            Button(p, c, W - M - 16 - 150, upY + 52, 150, 28, "Open UsageBubbles", openHot);
        }
        y += 88 + 8;

        // ---- theme
        float thY = y;
        Card(p, c, M, thY, CW, 86);
        p.Text("Bubble theme", M + 16, thY + 21, 180, c.Ink);
        p.Small("Island background follows RustyFiles", M + 16, thY + 21, CW - 32, c.Soft, Align.Right);
        p.BoxBorder(M + 16, thY + 40, CW - 32, 34, 8, c.Well, c.Line);
        string[] themes = ["Windows", "Light", "Dark"];
        float segW = (CW - 32) / 3;
        for (int i = 0; i < 3; i++)
        {
            float sx = M + 16 + i * segW;
            bool on = ThemeIndex(s.Theme) == i;
            if (on) p.Box(sx + 2, thY + 42, segW - 4, 30, 6, PluginApp.Look.Dark ? c.Pick : c.Pick);
            p.Text(themes[i], sx, thY + 57, segW, on ? c.Ink : c.Soft, Align.Centre);
        }
        y += 86 + 8;

        // ---- island background material
        float matY = y;
        Card(p, c, M, matY, CW, 108);
        p.Text("Island background", M + 16, matY + 18, 170, c.Ink);
        string active = RustyLook.MaterialName(PluginApp.Look.Material);
        string status = (PluginApp.Config.MaterialOverride ?? "").Length > 0 ? $"Custom · {active}" : $"RustyFiles · {active}";
        p.Small(status, M + 16, matY + 18, CW - 32, c.Soft, Align.Right);
        float chipW = (CW - 32 - 12) / 3f;
        int chosen = MaterialIndex(PluginApp.Config.MaterialOverride);
        if (chosen < 0) chosen = 0;
        for (int i = 0; i < 6; i++)
        {
            int row = i / 3, col = i % 3;
            float bx = M + 16 + col * (chipW + 6), by = matY + 38 + row * 32;
            bool on = i == chosen, hot = IsHot(Act.Material, i);
            p.BoxBorder(bx, by, chipW, 28, 7, on ? (PluginApp.Look.Dark ? 0x3E3E42u : 0xD8D8DCu) : hot ? c.Pick : c.Well, on ? c.Soft : c.Line);
            p.Small(MaterialLabels[i], bx, by + 14, chipW, on ? c.Ink : c.Soft, Align.Centre);
        }
        y += 108 + 8;

        // ---- colours
        float colY = y, barY = colY + 44;
        Card(p, c, M, colY, CW, 118);
        p.Text("Colours", M + 16, colY + 18, 75, c.Ink);
        bool resetHot = IsHot(Act.Reset);
        p.Small("Reset", W - M - 16 - 58, colY + 18, 58, resetHot ? c.Ink : c.Soft, Align.Right);
        float a = BarX + BarW * s.OrangeFrom / 100f, b = BarX + BarW * s.RedFrom / 100f;
        // colour bar: three clipped pills, each clickable
        uint[] colors = [Renderer.LevelColor(s, 0, PluginApp.Look.Dark), Renderer.LevelColor(s, 1, PluginApp.Look.Dark), Renderer.LevelColor(s, 2, PluginApp.Look.Dark)];
        (float from, float to)[] spans = [(BarX, a), (a, b), (b, BarX + BarW)];
        for (int i = 0; i < 3; i++)
        {
            bool swHot = IsHot(Act.Swatch, i);
            p.ClipX(spans[i].from, spans[i].to);
            p.Box(BarX, barY, BarW, BarH, BarH / 2f, swHot ? Renderer.Lighter(colors[i]) : colors[i]);
            p.NoClip();
        }
        p.Small($"{s.OrangeFrom}%", a - 30, colY + 30, 60, c.Ink, Align.Centre);
        p.Small($"{s.RedFrom}%", b - 30, colY + 30, 60, c.Ink, Align.Centre);
        foreach (var (hx, id) in new[] { (a, Act.Handle1), (b, Act.Handle2) })
        {
            bool hHot = IsHot(id);
            p.Box(hx - 6, barY - 6, 12, BarH + 12, 6, c.Card);
            p.Box(hx - 2, barY - 2, 4, BarH + 4, 2, hHot || _drag == (id == Act.Handle1 ? 1 : 2) ? c.Accent : c.Ink);
        }
        p.Small("Click a segment to pick its colour.", M + 16, barY + 42, CW - 32, c.Soft);
        p.Small("Drag a handle to move a threshold.", M + 16, barY + 57, CW - 32, c.Soft);
        y += 118 + 8;

        // ---- start-up
        Card(p, c, M, y, CW, 58);
        p.Text("Start with Windows", M + 16, y + 21, 260, c.Ink);
        p.Small("Opens at sign-in and follows rustyfiles' Dock", M + 16, y + 39, 310, c.Soft);
        Switch(p, c, W - M - 16 - 42, y + 29, Startup.IsOn);
        y += 58 + 10;

        // footer
        p.Small("Shares accounts and settings with UsageBubbles.", M + 4, y + 10, CW - 8, c.Soft, Align.Centre);
        p.Small("Island background follows RustyFiles' Dock theme.", M + 4, y + 26, CW - 8, c.Soft, Align.Centre);

        p.End();

    }

    void Card(PanelPainter p, PanelPalette c, float x, float y, float w, float h) => p.BoxBorder(x, y, w, h, 10, c.Card, c.Line);

    void Switch(PanelPainter p, PanelPalette c, float x, float mid, bool on)
    {
        const float w = 42, h = 22;
        if (on) p.Box(x, mid - h / 2, w, h, h / 2, c.Accent);
        else p.BoxBorder(x, mid - h / 2, w, h, h / 2, c.Well, c.Line);
        p.Box(on ? x + w - h + 3 : x + 3, mid - 8, 16, 16, 8, on ? c.OnAccent : c.Soft);
    }

    void Button(PanelPainter p, PanelPalette c, float x, float y, float w, float h, string text, bool hot)
    {
        p.BoxBorder(x, y, w, h, 7, hot ? c.Pick : c.Well, c.Line);
        p.Small(text, x, y + h / 2, w, hot ? c.Ink : c.Ink, Align.Centre);
    }

    static int ThemeIndex(ThemeChoice t) => t switch { ThemeChoice.Light => 1, ThemeChoice.Dark => 2, _ => 0 };

    static string Interval(int seconds) =>
        seconds < 60 ? $"{seconds} s" : seconds < 3600 ? $"{seconds / 60} min" : $"{seconds / 3600} h";

    void Redraw()
    {
        if (_hwnd != 0) RedrawWindow(_hwnd, null, 0, RDW_INVALIDATE | RDW_ERASE | RDW_ALLCHILDREN);
    }

    // ---------------------------------------------------------------- actions

    int HitTest(float x, float y)
    {
        BuildLayout();
        for (int i = _hits.Count - 1; i >= 0; i--)
            if (_hits[i].Has(x, y)) return i;
        return -1;
    }

    void Click(Hit hit)
    {
        var s = PluginApp.Settings;
        switch (hit.Act)
        {
            case Act.Close: Close(); return;
            case Act.ToggleFive:
                s.ShowFiveHour = !s.ShowFiveHour;
                PluginApp.UsageSettingsChanged(save: true);
                break;
            case Act.ToggleSwap:
                s.SwapLimits = !s.SwapLimits;
                PluginApp.UsageSettingsChanged(save: true);
                break;
            case Act.Account:
                if (PluginApp.Trackers.FirstOrDefault(t => t.Index == hit.Arg) is { } acc)
                {
                    var tc = acc.Config;
                    PluginApp.Config.SetHidden(tc, !PluginApp.Config.IsHidden(tc));
                    if (!PluginApp.Demo) PluginApp.Config.Save();
                    PluginApp.VisibilityChanged();
                }
                break;
            case Act.Less:
                s.UpdateSeconds = IntervalStep(s.UpdateSeconds, -1);
                Poller.CheckNow();
                PluginApp.UsageSettingsChanged(save: true);
                break;
            case Act.More:
                s.UpdateSeconds = IntervalStep(s.UpdateSeconds, +1);
                Poller.CheckNow();
                PluginApp.UsageSettingsChanged(save: true);
                break;
            case Act.Refresh:
                PluginApp.RefreshNow();
                break;
            case Act.OpenUsage:
                Startup.OpenUsageBubbles(PluginApp.Config);
                break;
            case Act.ThemeChoice:
                var choice = hit.Arg switch { 1 => ThemeChoice.Light, 2 => ThemeChoice.Dark, _ => ThemeChoice.MatchWindows };
                if (s.Theme != choice)
                {
                    s.Theme = choice;
                    PluginApp.UsageSettingsChanged(save: true);
                }
                break;
            case Act.Material:
                PluginApp.Config.MaterialOverride = hit.Arg >= 0 && hit.Arg < MaterialOpts.Length ? MaterialOpts[hit.Arg] : "";
                PluginApp.MaterialChanged();
                break;
            case Act.Reset:
                s.ResetColours();
                PluginApp.UsageSettingsChanged(save: true);
                break;
            case Act.Swatch:
                PickColour(hit.Arg);
                break;
            case Act.Handle1:
            case Act.Handle2:
                break;
            case Act.Startup:
                if (!PluginApp.Demo) Startup.Set(!Startup.IsOn);
                break;
        }
        Redraw();
    }

    static readonly int[] Intervals = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 15, 20, 30, 45, 60, 120, 300, 600, 1800, 3600];

    static int IntervalStep(int current, int direction)
    {
        if (direction > 0) return Intervals.FirstOrDefault(v => v > current, Intervals[^1]);
        return Intervals.LastOrDefault(v => v < current, Intervals[0]);
    }

    void PickColour(int level)
    {
        var s = PluginApp.Settings;
        _modal = true;
        fixed (uint* custom = Custom)
        {
            var c = new CHOOSECOLOR
            {
                Size = (uint)sizeof(CHOOSECOLOR), Owner = _hwnd, Custom = custom, Flags = CC_RGBINIT | CC_FULLOPEN,
                Result = PanelPainter.Bgr(Renderer.LevelColor(s, level, PluginApp.Look.Dark))
            };
            if (ChooseColor(&c) != 0)
            {
                uint rgb = PanelPainter.Bgr(c.Result);
                if (level == 0) s.Green = rgb;
                else if (level == 1) s.Orange = rgb;
                else s.Red = rgb;
                PluginApp.UsageSettingsChanged(save: true);
            }
        }
        _modal = false;
        if (_hwnd != 0)
        {
            SetForegroundWindow(_hwnd);
            Redraw();
        }
    }

    void DragTo(float logicalX)
    {
        var s = PluginApp.Settings;
        int percent = (int)MathF.Round((logicalX - BarX) / BarW * 100f);
        if (_drag == 1) s.OrangeFrom = Math.Clamp(percent, 1, s.RedFrom - 1);
        else if (_drag == 2) s.RedFrom = Math.Clamp(percent, s.OrangeFrom + 1, 100);
        else return;
        PluginApp.UsageSettingsChanged(save: false);
        Redraw();
    }

    float ToLogical(int px) => px / _scale;

    // ---------------------------------------------------------------- window messages

    [UnmanagedCallersOnly]
    static nint Proc(nint h, uint msg, nint w, nint l)
    {
        var me = _open;
        if (me == null || me._hwnd != h)
        {
            if (msg == WM_NCDESTROY || msg == WM_DESTROY) return DefWindowProc(h, msg, w, l);
            return DefWindowProc(h, msg, w, l);
        }
        switch (msg)
        {
            case WM_ERASEBKGND:
                return 1;
            case WM_PAINT:
                var ps = new PAINTSTRUCT();
                nint dc = BeginPaint(h, &ps);
                if (dc != 0)
                {
                    me.Paint(dc);
                    if (me._painter.Dc != 0) BitBlt(dc, 0, 0, me._w, me._h, me._painter.Dc, 0, 0, SRCCOPY);
                    EndPaint(h, &ps);
                }
                return 0;
            case WM_ACTIVATE:
                if ((w & 0xFFFF) == WA_INACTIVE && !me._modal) me.Close();
                return 0;
            case WM_KEYDOWN:
                if (w == 0x1B) me.Close(); // Escape
                return 0;
            case WM_MOUSEMOVE:
                float mx = me.ToLogical((short)(l & 0xFFFF)), my = me.ToLogical((short)((l >> 16) & 0xFFFF));
                if (me._drag >= 0)
                {
                    me.DragTo(mx);
                    return 0;
                }
                int hit = me.HitTest(mx, my);
                int na = hit >= 0 ? (int)me._hits[hit].Act : -1, ng = hit >= 0 ? me._hits[hit].Arg : -1;
                if (na != me._hotAct || ng != me._hotArg)
                {
                    me._hotAct = na;
                    me._hotArg = ng;
                    me.Redraw();
                }
                return 0;
            case WM_LBUTTONDOWN:
                SetFocus(h);
                float lx = me.ToLogical((short)(l & 0xFFFF)), ly = me.ToLogical((short)((l >> 16) & 0xFFFF));
                int hi = me.HitTest(lx, ly);
                if (hi >= 0)
                {
                    var hh = me._hits[hi];
                    if (hh.Act is Act.Handle1 or Act.Handle2)
                    {
                        me._drag = hh.Act == Act.Handle1 ? 1 : 2;
                        SetCapture(h);
                        me.DragTo(lx);
                    }
                    else
                    {
                        me.Click(hh);
                    }
                }
                return 0;
            case WM_LBUTTONUP:
                if (me._drag >= 0)
                {
                    ReleaseCapture();
                    me._drag = -1;
                    PluginApp.SaveUsageSettings();
                    me.Redraw();
                }
                return 0;
            case WM_CAPTURECHANGED:
                if (me._drag >= 0)
                {
                    me._drag = -1;
                    PluginApp.SaveUsageSettings();
                    me.Redraw();
                }
                return 0;
            case WM_SETTINGCHANGE:
            case WM_THEMECHANGED:
                me.Redraw();
                return 0;
            case WM_CLOSE:
                me.Close();
                return 0;
            case WM_NCDESTROY:
                me._painter.Free();
                if (_open == me) _open = null;
                return DefWindowProc(h, msg, w, l);
        }
        return DefWindowProc(h, msg, w, l);
    }
}
