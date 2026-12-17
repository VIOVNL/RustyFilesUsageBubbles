using System.Runtime.InteropServices;
using static UsageBubbles.Native;

namespace UsageBubbles;

/// <summary>
/// One floating island, immediately left of a rustyfiles Dock right island. Two windows make it: a never-activated top-level window
/// that carries the background material (Acrylic blur for Mica / Mica Alt / Acrylic / Glass, or nothing for Solid) and a layered child
/// that draws UsageBubbles' animated bubbles with per-pixel transparency over it. Right-click opens the menu; "Settings" opens the
/// flyout. Every monitor gets its own island.
/// </summary>
sealed unsafe class IslandWindow : IDisposable
{
    const string ClassName = "RustyFilesUsageBubblesIsland";
    static bool _registered;
    static readonly Dictionary<nint, IslandWindow> All = [];

    nint _backHwnd, _contentHwnd;
    public readonly string Device;
    public bool Visible { get; private set; }
    public nint RightHwnd { get; private set; }
    /// <summary>The window that receives input and anchors the settings flyout (the layered content child).</summary>
    public nint Hwnd => _contentHwnd;
    public ScreenRect Glass => _glass;

    ScreenRect _glass;

    // layout, in device pixels
    int _width, _height, _padX, _bubblePx, _gap, _radius;

    // what the island was last built from
    int _signature;
    List<TrackerRuntime> _runtimes = [];
    readonly List<BubbleState> _bubbles = [];
    HashSet<int> _visible = [];
    RustyLook _look = RustyLook.None;
    int _settingsVersion = -1, _runtimesVersion = -1, _visibilityVersion = -1;
    bool _tracked;

    // the background material currently on the top-level window
    bool _materialApplied, _appliedBlur, _blurActive;
    uint _appliedTint;

    // the layered child's canvas
    nint _dc, _dib, _old;
    uint* _bits;
    int _cw, _ch;

    public IslandWindow(string device)
    {
        Device = device;
        if (!_registered)
        {
            PluginApp.Register(ClassName, &Proc);
            _registered = true;
        }
        const uint backEx = WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
        _backHwnd = CreateWindowEx(backEx, ClassName, "Usage Bubbles", WS_POPUP | WS_CLIPCHILDREN, 0, 0, 1, 1, 0, 0, PluginApp.Instance, 0);
        All[_backHwnd] = this;
        const uint childEx = WS_EX_LAYERED | WS_EX_NOACTIVATE;
        _contentHwnd = CreateWindowEx(childEx, ClassName, "", WS_CHILD | WS_VISIBLE, 0, 0, 1, 1, _backHwnd, 0, PluginApp.Instance, 0);
        All[_contentHwnd] = this;
        Tip.Add(_contentHwnd);
        _tracked = true;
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

        _look = look;
        float dpi = dock.Monitor.DpiScale;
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

        // sources changed: rebuild the bubble states (hidden accounts keep a state so unhiding them needs no new source)
        if (!ReferenceEquals(runtimes, _runtimes) || _bubbles.Count != runtimes.Count || _runtimesVersion != runtimesVersion)
        {
            _runtimes = runtimes;
            _runtimesVersion = runtimesVersion;
            _bubbles.Clear();
            foreach (var t in runtimes) _bubbles.Add(new BubbleState(t, bubblePx, dip, settings, bubbleDark));
        }
        _settingsVersion = settingsVersion;
        _visibilityVersion = visibilityVersion;
        _visible.Clear();
        int n = 0;
        for (int i = 0; i < runtimes.Count; i++)
        {
            bool shown = !config.IsHidden(runtimes[i].Config);
            if (shown) { _visible.Add(i); n++; }
            _bubbles[i].Configure(bubblePx, dip, settings, bubbleDark);
        }

        // bubbles and side padding only; the settings live in the right-click menu, not on a gear button
        _width = n > 0 ? _padX * 2 + n * bubblePx + (n - 1) * _gap : height;

        int dockGap = (int)MathF.Round(8f * look.UnitPx(dpi), MidpointRounding.AwayFromZero);
        var placed = DockScanner.PlaceIsland(dock, _width, dockGap);
        if (placed is not { } g)
        {
            Hide();
            return;
        }
        _glass = g;
        RightHwnd = dock.Right.Hwnd;

        EnsureCanvas(_width, _height);
        ResizeChild();
        ApplyMaterial(look);
        Render();
        Present();
        Reshape();
        if (IsWindow(RightHwnd) != 0)
            SetWindowPos(_backHwnd, RightHwnd, g.L, g.T, _width, _height, SWP_NOACTIVATE | SWP_NOOWNERZORDER);
        else
            SetWindowPos(_backHwnd, 0, g.L, g.T, _width, _height, SWP_NOACTIVATE | SWP_NOOWNERZORDER);
        if (!Visible)
        {
            ShowWindow(_backHwnd, SW_SHOWNOACTIVATE);
            Visible = true;
        }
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
            ShowWindow(_backHwnd, 0);
            Visible = false;
        }
        _glass = default;
    }

    /// <summary>Sets the top-level window's material: Windows' Acrylic blur tinted with the RustyFiles palette, or plain solid.</summary>
    void ApplyMaterial(RustyLook look)
    {
        byte a = (byte)Math.Clamp((int)MathF.Round((look.Blurred ? look.FillAlpha : 0f) * 255f), 0, 255);
        uint tint = ((uint)a << 24) | ((look.FillRgb & 0xFF) << 16) | (look.FillRgb & 0xFF00) | ((look.FillRgb >> 16) & 0xFF);
        bool wantBlur = look.Blurred;
        if (_materialApplied && wantBlur == _appliedBlur && tint == _appliedTint) return;
        _materialApplied = true;
        _appliedBlur = wantBlur;
        _appliedTint = tint;
        var pol = new AccentPolicy { State = wantBlur ? ACCENT_ENABLE_ACRYLICBLURBEHIND : ACCENT_DISABLED, Flags = 2, GradientColor = tint, AnimationId = 0 };
        var data = new WindowCompositionAttribData { Attrib = WCA_ACCENT_POLICY, Data = (nint)(&pol), Size = (uint)sizeof(AccentPolicy) };
        int ok = 0;
        try { ok = SetWindowCompositionAttribute(_backHwnd, &data); }
        catch (Exception e) when (e is EntryPointNotFoundException or DllNotFoundException) { }
        _blurActive = wantBlur && ok != 0;
    }

    void ResizeChild()
    {
        if (_contentHwnd != 0) SetWindowPos(_contentHwnd, 0, 0, 0, _width, _height, SWP_NOZORDER | SWP_NOACTIVATE);
    }

    void Reshape()
    {
        nint region = CreateRoundRectRgn(0, 0, _width + 1, _height + 1, Math.Max(1, _radius * 2), Math.Max(1, _radius * 2));
        if (region != 0) SetWindowRgn(_backHwnd, region, 1);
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
            Present();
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
            Present();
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

    public string Describe()
    {
        var sb = new System.Text.StringBuilder();
        foreach (var b in _bubbles)
        {
            if (!_visible.Contains(b.Tracker.Index)) continue;
            if (sb.Length > 0) sb.Append("\n\n");
            sb.Append(PluginApp.Describe(b.Tracker.Config, b.Tracker.Source));
        }
        return sb.Length > 0 ? sb.ToString() : "Usage Bubbles — no accounts shown on the island";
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

    /// <summary>Paints the transparent content layer: optional fill (Solid or blur fallback), rim, and every visible bubble.</summary>
    void Render()
    {
        if (_bits == null || _cw <= 0 || _ch <= 0) return;
        nint bmp = 0, g = 0;
        if (GdipCreateBitmapFromScan0(_cw, _ch, _cw * 4, PixelFormat32bppPARGB, _bits, &bmp) != 0) return;
        if (GdipGetImageGraphicsContext(bmp, &g) != 0)
        {
            GdipDisposeImage(bmp);
            return;
        }
        GdipSetSmoothingMode(g, SmoothingModeAntiAlias);
        GdipSetPixelOffsetMode(g, PixelOffsetModeHalf);
        GdipGraphicsClear(g, 0);

        // Solid (or the fallback when Windows refuses Acrylic): paint the rounded fill ourselves. With Acrylic running behind,
        // the interior stays transparent so the blurred backdrop shows through, like Mica / Acrylic / Glass in RustyFiles.
        if (!_blurActive)
        {
            float alpha = _look.Material == IslandMaterial.Solid ? _look.FillAlpha : _look.FallbackAlpha;
            byte a = (byte)Math.Clamp((int)MathF.Round(alpha * 255f), 0, 255);
            uint fill = ((uint)a << 24) | (_look.FillRgb & 0xFFFFFF);
            nint fp = PillPath(1f, _cw - 2f, _ch - 2f);
            nint fb;
            GdipCreateSolidFill(fill, &fb);
            GdipFillPath(g, fb, fp);
            GdipDeleteBrush(fb);
            GdipDeletePath(fp);
        }

        // the glass rim: slightly stronger on Glass and Mica Alt, subtle on Solid
        float rimAlpha = _look.Material switch
        {
            IslandMaterial.Glass => _look.Dark ? 0.22f : 0.30f,
            IslandMaterial.MicaAlt => _look.Dark ? 0.14f : 0.16f,
            IslandMaterial.Mica => _look.Dark ? 0.11f : 0.12f,
            IslandMaterial.Acrylic => _look.Dark ? 0.13f : 0.15f,
            _ => _look.Dark ? 0.10f : 0.08f
        };
        byte ra = (byte)Math.Clamp((int)MathF.Round(rimAlpha * 255f), 0, 255);
        uint rim = ((uint)ra << 24) | (_look.Dark ? 0xFFFFFFu : 0x000000u);
        nint rp = PillPath(0.5f, _cw - 1f, _ch - 1f);
        nint pen;
        GdipCreatePen1(rim, 1f, 0, &pen);
        GdipDrawPath(g, pen, rp);
        GdipDeletePen(pen);
        GdipDeletePath(rp);

        GdipDeleteGraphics(g);
        GdipDisposeImage(bmp);

        // bubbles: premultiplied buffers composited straight over the canvas bits
        int x = _padX;
        foreach (int i in _visible.OrderBy(i => i))
        {
            _bubbles[i].Composite(_bits, _cw, _ch, x, (_ch - _bubblePx) / 2);
            x += _bubblePx + _gap;
        }
    }

    nint PillPath(float inset, float w, float h)
    {
        nint path;
        GdipCreatePath(FillModeWinding, &path);
        float x = inset, y = inset;
        float r = Math.Clamp(_radius - inset, 0.01f, Math.Min(w, h) / 2f), d = 2 * r;
        GdipAddPathArc(path, x, y, d, d, 180, 90);
        GdipAddPathArc(path, x + w - d, y, d, d, 270, 90);
        GdipAddPathArc(path, x + w - d, y + h - d, d, d, 0, 90);
        GdipAddPathArc(path, x, y + h - d, d, d, 90, 90);
        GdipClosePathFigure(path);
        return path;
    }

    void Present()
    {
        if (_dc == 0 || _contentHwnd == 0) return;
        POINT zero = default;
        SIZE size = new() { W = _cw, H = _ch };
        var blend = new BLENDFUNCTION { Alpha = 255, Format = AC_SRC_ALPHA };
        UpdateLayeredWindow(_contentHwnd, 0, &zero, &size, _dc, &zero, 0, &blend, ULW_ALPHA);
    }

    // ---------------------------------------------------------------- messages

    static nint BackProc(nint h, uint msg, nint w, nint l)
    {
        switch (msg)
        {
            case WM_ERASEBKGND:
                return 1;
            case WM_PAINT:
                var ps = new PAINTSTRUCT();
                nint dc = BeginPaint(h, &ps);
                EndPaint(h, &ps);
                return 0;
            case WM_MOUSEACTIVATE:
                return MA_NOACTIVATE;
            case WM_RBUTTONUP:
                if (All.TryGetValue(h, out var me)) PluginApp.ShowIslandMenu(me, 0, 0);
                return 0;
        }
        return DefWindowProc(h, msg, w, l);
    }

    [UnmanagedCallersOnly]
    static nint Proc(nint h, uint msg, nint w, nint l)
    {
        if (!All.TryGetValue(h, out var me)) return DefWindowProc(h, msg, w, l);
        if (h == me._backHwnd) return BackProc(h, msg, w, l);
        switch (msg)
        {
            case WM_MOUSEACTIVATE:
                return MA_NOACTIVATE;
            case WM_LBUTTONDOWN:
            case WM_LBUTTONUP:
                return 0;
            case WM_RBUTTONUP:
                Tip.Hide();
                PluginApp.ShowIslandMenu(me, 0, 0);
                return 0;
            case WM_NOTIFY:
                var n = (NMTTDISPINFO*)l;
                if (n->Code == TTN_GETDISPINFO) n->Text = Tip.Text(me.Describe());
                return 0;
        }
        return DefWindowProc(h, msg, w, l);
    }

    public void Dispose()
    {
        if (_tracked)
        {
            Tip.Remove(_contentHwnd);
            _tracked = false;
        }
        All.Remove(_backHwnd);
        All.Remove(_contentHwnd);
        FreeCanvas();
        if (_contentHwnd != 0) DestroyWindow(_contentHwnd);
        if (_backHwnd != 0) DestroyWindow(_backHwnd);
        _contentHwnd = _backHwnd = 0;
    }
}
