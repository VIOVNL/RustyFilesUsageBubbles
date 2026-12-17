using System.Runtime.InteropServices;
using static UsageBubbles.Native;

namespace UsageBubbles;

/// <summary>
/// One floating island immediately left of a rustyfiles Dock right island. A layered, never-activated top-level window holding the
/// UsageBubbles bubbles over a backdrop painted from what is actually behind it: the window excludes itself from screen capture
/// (WDA_EXCLUDEFROMCAPTURE), captures the rectangle behind it with BitBlt, and MaterialRenderer blurs and tints that for Glass, Mica,
/// Mica Alt or Acrylic — so the pill has the real colours behind it and a smooth anti-aliased rounded edge. Right-click opens the
/// menu; "Settings" opens the flyout. Every monitor gets its own island.
/// </summary>
sealed unsafe class IslandWindow : IDisposable
{
    const string ClassName = "RustyFilesUsageBubblesIsland";
    static bool _registered;
    static readonly Dictionary<nint, IslandWindow> All = [];

    nint _hwnd;
    public readonly string Device;
    public bool Visible { get; private set; }
    public nint RightHwnd { get; private set; }
    public nint Hwnd => _hwnd;
    public ScreenRect Glass => _glass;

    ScreenRect _glass;

    // layout, in device pixels
    int _width, _height, _padX, _bubblePx, _gap, _radius;
    float _dpi = 1f;

    // what the island was last built from
    int _signature;
    List<TrackerRuntime> _runtimes = [];
    readonly List<BubbleState> _bubbles = [];
    HashSet<int> _visible = [];
    RustyLook _look = RustyLook.None;

    // hover card timing: shown after the pointer rests on the island for a moment
    const nint HoverTimer = 7;
    const uint HoverDelay = 450;
    bool _tracking;
    int _hoverBubble = -1;

    // the backdrop material
    readonly MaterialRenderer _material = new();
    int _strip = 4;
    uint[] _recon = [];

    // the layered window's canvas
    nint _dc, _dib, _old;
    uint* _bits;
    int _cw, _ch;

    // the capture canvas (the rectangle behind the island, without this window)
    nint _capDc, _capDib, _capOld;
    uint* _capBits;
    int _capW, _capH;

    public IslandWindow(string device)
    {
        Device = device;
        if (!_registered)
        {
            PluginApp.Register(ClassName, &Proc);
            _registered = true;
        }
        const uint ex = WS_EX_LAYERED | WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
        _hwnd = CreateWindowEx(ex, ClassName, "Usage Bubbles", WS_POPUP, 0, 0, 1, 1, 0, 0, PluginApp.Instance, 0);
        All[_hwnd] = this;
        // Our own window must never appear in the capture it takes of what is behind it. On older Windows without this API the
        // island falls back to the plain translucent fill instead of feeding its own pixels back into the blur.
    }

    public IReadOnlyList<BubbleState> Bubbles => _bubbles;

    /// <summary>
    /// Rebuilds the island against the current Dock geometry, theme material, accounts and settings. Does nothing when nothing
    /// relevant changed, so the dock watcher can call it as often as it likes.
    /// </summary>
    public void Update(DockMonitor dock, RustyLook look, List<TrackerRuntime> runtimes, Settings settings, bool bubbleDark,
        PluginConfig config, int runtimesVersion, int settingsVersion, int visibilityVersion)
    {
        var hash = new HashCode();
        hash.Add(dock.Right.Hwnd); hash.Add(dock.Right.Glass); hash.Add(dock.Others.Count); hash.Add(OthersHash(dock.Others));
        hash.Add(look); hash.Add(runtimesVersion); hash.Add(settingsVersion); hash.Add(visibilityVersion); hash.Add(bubbleDark);
        int sig = hash.ToHashCode();
        if (sig == _signature) return;
        _signature = sig;

        var oldLook = _look;
        _look = look;
        if (!oldLook.Equals(look)) _material.Invalidate();
        float dpi = dock.Monitor.DpiScale;
        _dpi = dpi;
        float sideUnit = look.SideUnitPx(dpi);
        int height = dock.Right.Glass.Height;
        int yPad = Math.Max(2, (int)MathF.Round(4f * sideUnit, MidpointRounding.AwayFromZero));
        int bubblePx = Math.Max(10, height - 2 * yPad);
        _padX = Math.Max(4, (int)MathF.Round(10f * sideUnit, MidpointRounding.AwayFromZero));
        _gap = Math.Max(2, (int)MathF.Round(6f * sideUnit, MidpointRounding.AwayFromZero));
        _bubblePx = bubblePx;
        _height = height;
        _radius = look.RadiusPx(dpi, height);
        int dip = Math.Max(12, (int)MathF.Round(bubblePx / Math.Max(0.1f, dpi)));

        if (!ReferenceEquals(runtimes, _runtimes) || _bubbles.Count != runtimes.Count || _runtimes.Count != runtimes.Count)
        {
            _runtimes = runtimes;
            _bubbles.Clear();
            foreach (var t in runtimes) _bubbles.Add(new BubbleState(t, bubblePx, dip, settings, bubbleDark));
        }
        _visible.Clear();
        int n = 0;
        for (int i = 0; i < runtimes.Count && i < _bubbles.Count; i++)
        {
            bool shown = !config.IsHidden(runtimes[i].Config);
            if (shown) { _visible.Add(i); n++; }
            _bubbles[i].Configure(bubblePx, dip, settings, bubbleDark);
        }

        // bubbles and side padding only; the settings live in the right-click menu, not on a gear button
        _width = n > 0 ? _padX * 2 + n * bubblePx + (n - 1) * _gap : height;

        int dockGap = (int)MathF.Round(8f * look.UnitPx(dpi), MidpointRounding.AwayFromZero);
        _strip = Math.Max(2, dockGap);
        var placed = DockScanner.PlaceIsland(dock, _width, dockGap);
        if (placed is not { } g)
        {
            Hide();
            return;
        }
        _glass = g;
        RightHwnd = dock.Right.Hwnd;

        EnsureCanvas(_width, _height);
        if (look.Blurred) CaptureAndProcess();
        else _material.Invalidate();
        Render();
        Present(g);
        if (!Visible)
        {
            ShowWindow(_hwnd, SW_SHOWNOACTIVATE);
            Visible = true;
        }
        if (IsWindow(RightHwnd) != 0)
            SetWindowPos(_hwnd, RightHwnd, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_NOOWNERZORDER);
    }

    static int OthersHash(IReadOnlyList<ScreenRect> others)
    {
        var h = new HashCode();
        foreach (var o in others) h.Add(o);
        return h.ToHashCode();
    }

    void Hide()
    {
        if (Visible)
        {
            ShowWindow(_hwnd, 0);
            Visible = false;
        }
        _glass = default;
    }

    /// <summary>
    /// Captures the rectangle behind the island and rebuilds its blurred/tinted backdrop for the current material. Called by the
    /// background timer while the island is visible, and once before it is first shown.
    /// </summary>
    public void RefreshBackground()
    {
        if (!Visible || !_look.Blurred || _width <= 0 || _height <= 0) return;
        if (CaptureAndProcess())
        {
            Render();
            if (Visible) Present(_glass);
        }
    }

    /// <summary>
    /// Reads the two narrow strips of real screen just outside the pill (in the Dock's gaps, so this window is not in the captured
    /// rectangle at all), rebuilds the hidden backdrop row by row from them and hands it to MaterialRenderer. No capture exclusion,
    /// no hiding, no flicker; the island stays in screenshots and screen recordings.
    /// </summary>
    bool CaptureAndProcess()
    {
        if (!_look.Blurred || _width <= 0 || _height <= 0 || _glass == default) return false;
        int strip = Math.Max(2, _strip);
        int capW = _width + 2 * strip;
        EnsureCaptureCanvas(capW, _height);
        if (_capDc == 0) return false;
        nint screen = GetDC(0);
        if (screen == 0) return false;
        int ok = BitBlt(_capDc, 0, 0, capW, _height, screen, _glass.L - strip, _glass.T, SRCCOPY | CAPTUREBLT);
        ReleaseDC(0, screen);
        if (ok == 0) { _material.Invalidate(); return false; }
        GdiFlush();
        if (_recon.Length != _width * _height) _recon = new uint[_width * _height];
        fixed (uint* outp = _recon)
        {
            MaterialRenderer.Reconstruct(_capBits, capW, _width, _height, strip, outp);
            _material.Process(outp, _width, _height, _look, _dpi);
        }
        return _material.Ready;
    }

    /// <summary>The bubbles currently shown on the island, in left-to-right order (for the hover card).</summary>
    public BubbleState? VisibleBubble(int index) =>
        index >= 0 && index < _bubbles.Count && _visible.Contains(index) ? _bubbles[index] : null;

    /// <summary>The bubble's square on screen, in physical pixels, for anchoring its hover card.</summary>
    public ScreenRect BubbleRect(int index)
    {
        if (VisibleBubble(index) == null) return default;
        int yTop = (_height - _bubblePx) / 2;
        int x = _padX;
        foreach (int i in _visible.OrderBy(i => i))
        {
            if (i == index) return new ScreenRect(_glass.L + x, _glass.T + yTop, _glass.L + x + _bubblePx, _glass.T + yTop + _bubblePx);
            x += _bubblePx + _gap;
        }
        return default;
    }

    /// <summary>Which visible bubble (by tracker index) lies under a client point, or -1 for the glass/padding between bubbles.</summary>
    int BubbleAt(int x, int y)
    {
        int yTop = (_height - _bubblePx) / 2;
        if (y < yTop || y >= yTop + _bubblePx) return -1;
        int pos = _padX;
        foreach (int i in _visible.OrderBy(i => i))
        {
            if (x >= pos && x < pos + _bubblePx) return i;
            pos += _bubblePx + _gap;
        }
        return -1;
    }

    /// <summary>Called when the settings panel saved or the poller got a reading.</summary>
    public void Wake() => PluginApp.WakeAnimation();

    public bool UsageChanged(int runtimeIndex)
    {
        var b = _bubbles.FirstOrDefault(x => x.Tracker.Index == runtimeIndex);
        if (b == null) return false;
        bool busy = b.UsageChanged();
        if (Visible && _visible.Contains(runtimeIndex))
        {
            Render();
            Present(_glass);
        }
        if (busy) Wake();
        return busy;
    }

    /// <summary>One animation tick. Returns whether the island wants the fast 16 ms clock; Active says whether it wants frames at all.</summary>
    public bool Flow(float dt)
    {
        if (!Visible) return false;
        bool fast = false, any = false;
        foreach (int i in _visible)
        {
            fast |= _bubbles[i].Flow(dt);
            if (_bubbles[i].Active) any = true;
        }
        if (any)
        {
            Render();
            Present(_glass);
        }
        return fast;
    }

    public bool Active
    {
        get
        {
            if (!Visible) return false;
            foreach (int i in _visible)
                if (_bubbles[i].Active) return true;
            return false;
        }
    }

    // ---------------------------------------------------------------- painting

    void EnsureCanvas(int w, int h)
    {
        if (w == _cw && h == _ch && _dib != 0) return;
        FreeCanvas();
        var info = new BITMAPINFO { Size = 40, Width = w, Height = -h, Planes = 1, Bits = 32 };
        void* bits;
        _dc = CreateCompatibleDC(0);
        _dib = CreateDIBSection(_dc, &info, 0, &bits, 0, 0);
        if (_dib == 0)
        {
            FreeCanvas();
            return;
        }
        _old = SelectObject(_dc, _dib);
        _bits = (uint*)bits;
        _cw = w;
        _ch = h;
    }

    void FreeCanvas()
    {
        if (_dib != 0)
        {
            SelectObject(_dc, _old);
            DeleteObject(_dib);
        }
        if (_dc != 0) DeleteDC(_dc);
        _dc = _dib = 0;
        _bits = null;
        _cw = _ch = 0;
    }

    void EnsureCaptureCanvas(int w, int h)
    {
        if (w == _capW && h == _capH && _capDib != 0) return;
        FreeCaptureCanvas();
        var info = new BITMAPINFO { Size = 40, Width = w, Height = -h, Planes = 1, Bits = 32 };
        void* bits;
        _capDc = CreateCompatibleDC(0);
        _capDib = CreateDIBSection(_capDc, &info, 0, &bits, 0, 0);
        if (_capDib == 0)
        {
            FreeCaptureCanvas();
            return;
        }
        _capOld = SelectObject(_capDc, _capDib);
        _capBits = (uint*)bits;
        _capW = w;
        _capH = h;
    }

    void FreeCaptureCanvas()
    {
        if (_capDib != 0)
        {
            SelectObject(_capDc, _capOld);
            DeleteObject(_capDib);
        }
        if (_capDc != 0) DeleteDC(_capDc);
        _capDc = _capDib = 0;
        _capBits = null;
        _capW = _capH = 0;
    }

    /// <summary>Paints the rounded material backdrop and composites every visible bubble over it.</summary>
    void Render()
    {
        if (_bits == null || _cw <= 0 || _ch <= 0) return;
        for (int i = 0; i < _cw * _ch; i++) _bits[i] = 0;
        _material.Draw(_bits, _cw, _ch, _look, _dpi, _radius, _look.Blurred, _look.FillAlpha);
        int x = _padX;
        foreach (int i in _visible.OrderBy(i => i))
        {
            _bubbles[i].Composite(_bits, _cw, _ch, x, (_ch - _bubblePx) / 2);
            x += _bubblePx + _gap;
        }
    }

    void Present(ScreenRect g)
    {
        if (_dc == 0) return;
        POINT pos = new() { X = g.L, Y = g.T }, zero = default;
        SIZE size = new() { W = _cw, H = _ch };
        var blend = new BLENDFUNCTION { Alpha = 255, Format = AC_SRC_ALPHA };
        UpdateLayeredWindow(_hwnd, 0, &pos, &size, _dc, &zero, 0, &blend, ULW_ALPHA);
    }

    // ---------------------------------------------------------------- messages

    [UnmanagedCallersOnly]
    static nint Proc(nint h, uint msg, nint w, nint l)
    {
        if (!All.TryGetValue(h, out var me)) return DefWindowProc(h, msg, w, l);
        switch (msg)
        {
            case WM_MOUSEACTIVATE:
                return MA_NOACTIVATE;
            case WM_LBUTTONDOWN:
            case WM_LBUTTONUP:
                return 0;
            case WM_MOUSEMOVE:
                if (!me._tracking)
                {
                    me._tracking = true;
                    var track = new TRACKMOUSEEVENT { Size = (uint)sizeof(TRACKMOUSEEVENT), Flags = TME_LEAVE, Hwnd = h };
                    TrackMouseEvent(&track);
                }
                int hit = me.BubbleAt((short)(l & 0xFFFF), (short)((l >> 16) & 0xFFFF));
                if (hit != me._hoverBubble)
                {
                    me._hoverBubble = hit;
                    KillTimer(h, HoverTimer);
                    PluginApp.HideTooltip(me);
                    if (hit >= 0) SetTimer(h, HoverTimer, HoverDelay, 0);
                }
                return 0;
            case WM_MOUSELEAVE:
                me._tracking = false;
                me._hoverBubble = -1;
                KillTimer(h, HoverTimer);
                PluginApp.HideTooltip(me);
                return 0;
            case WM_TIMER:
                if (w == HoverTimer)
                {
                    KillTimer(h, HoverTimer);
                    if (me._hoverBubble >= 0) PluginApp.ShowTooltip(me, me._hoverBubble);
                    return 0;
                }
                break;
            case WM_RBUTTONUP:
                me._hoverBubble = -1;
                KillTimer(h, HoverTimer);
                PluginApp.HideTooltip(me);
                PluginApp.ShowIslandMenu(me, 0, 0);
                return 0;
        }
        return DefWindowProc(h, msg, w, l);
    }

    public void Dispose()
    {
        PluginApp.HideTooltip(this);
        All.Remove(_hwnd);
        FreeCanvas();
        FreeCaptureCanvas();
        if (_hwnd != 0) DestroyWindow(_hwnd);
        _hwnd = 0;
    }
}
