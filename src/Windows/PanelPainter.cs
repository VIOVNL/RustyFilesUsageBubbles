using static UsageBubbles.Native;

namespace UsageBubbles;

/// <summary>Where one line of text stands in its box. Vertically it is always centred.</summary>
enum Align { Left, Centre = 1, Right = 2 }

/// <summary>
/// Draws the settings flyout into a 32-bit picture: shapes first with GDI+, then text with GDI. Positions are logical px at 100 %
/// scaling; the painter applies the monitor's DPI to everything.
/// </summary>
sealed unsafe class PanelPainter
{
    readonly List<(string Text, RECT Box, nint Font, uint Color, Align Align)> _texts = [];
    nint _bitmap, _old, _graphics;
    nint _normal, _small, _strong, _title;
    float _scale;
    int _w, _h;

    public nint Dc { get; private set; }

    public void Resize(int w, int h, float scale)
    {
        if (Dc != 0 && w == _w && h == _h && Math.Abs(scale - _scale) < 0.001f) return;
        Free();
        (_w, _h, _scale) = (w, h, scale);
        var info = new BITMAPINFO { Size = 40, Width = w, Height = -h, Planes = 1, Bits = 32 };
        void* bits;
        Dc = CreateCompatibleDC(0);
        _bitmap = CreateDIBSection(Dc, &info, 0, &bits, 0, 0);
        _old = SelectObject(Dc, _bitmap);
        _normal = Font(14, 400);
        _small = Font(12, 400);
        _strong = Font(14, 600);
        _title = Font(20, 600);
    }

    nint Font(int size, int weight)
    {
        string face = Renderer.HasFont("Segoe UI Variable Text") ? "Segoe UI Variable Text" : "Segoe UI";
        return CreateFont(-(int)MathF.Round(size * _scale), 0, 0, 0, weight, 0, 0, 0, DEFAULT_CHARSET, 0, 0, CLEARTYPE_QUALITY, 0, face);
    }

    public void Begin(uint back)
    {
        nint g;
        GdipCreateFromHDC(Dc, &g);
        _graphics = g;
        GdipGraphicsClear(g, 0xFF000000 | back);
        GdipSetSmoothingMode(g, SmoothingModeAntiAlias);
        GdipSetPixelOffsetMode(g, PixelOffsetModeHalf);
    }

    public void End()
    {
        GdipDeleteGraphics(_graphics);
        SetBkMode(Dc, TRANSPARENT);
        foreach (var (text, box, font, color, align) in _texts)
        {
            var r = box;
            SelectObject(Dc, font);
            SetTextColor(Dc, Bgr(color));
            DrawText(Dc, text, text.Length, &r, (uint)align | DT_VCENTER | DT_SINGLELINE | DT_NOPREFIX);
        }
        _texts.Clear();
    }

    public int Px(float v) => (int)MathF.Round(v * _scale);

    public void Box(float x, float y, float w, float h, float radius, uint color) =>
        Fill(Px(x), Px(y), Px(x + w) - Px(x), Px(y + h) - Px(y), radius * _scale, 0xFF000000 | color);

    public void BoxBorder(float x, float y, float w, float h, float radius, uint color, uint line)
    {
        int thin = Math.Max(1, (int)_scale);
        int left = Px(x), top = Px(y), width = Px(x + w) - left, height = Px(y + h) - top;
        Fill(left, top, width, height, radius * _scale, 0xFF000000 | line);
        Fill(left + thin, top + thin, width - 2 * thin, height - 2 * thin, Math.Max(0.01f, radius * _scale - thin), 0xFF000000 | color);
    }

    /// <summary>A horizontal line.</summary>
    public void Line(float x, float y, float w, uint color) => Fill(Px(x), Px(y), Math.Max(1, Px(x + w) - Px(x)), Math.Max(1, (int)_scale), 0, 0xFF000000 | color);

    public void VLine(float x, float y, float h, uint color) => Fill(Px(x), Px(y), Math.Max(1, (int)MathF.Round(_scale)), Math.Max(1, Px(y + h) - Px(y)), 0, 0xFF000000 | color);

    public void Ring(float x, float y, float w, float h, float radius, uint color)
    {
        nint pen, path = Path(Px(x) + 1, Px(y) + 1, Px(w) - 2, Px(h) - 2, radius * _scale);
        GdipCreatePen1(0xFF000000 | color, 2f, 0, &pen);
        GdipDrawPath(_graphics, pen, path);
        GdipDeletePen(pen);
        GdipDeletePath(path);
    }

    /// <summary>
    /// A provider logo in a round badge, using the same Lobe Icons marks as UsageBubbles' bubbles: Claude is white on orange;
    /// Codex and OpenCode are drawn in the theme's ink on a light disc in dark mode and reversed in light mode.
    /// </summary>
    public void Logo(float cx, float cy, float r, Provider provider, bool dark)
    {
        uint bg = provider == Provider.Claude ? 0xD97757u : dark ? 0xFFFFFFu : 0x16181Cu;
        uint mark = provider == Provider.Claude ? 0xFFFFFFu : dark ? 0x16181Cu : 0xFFFFFFu;
        GdipResetWorldTransform(_graphics);
        nint b;
        GdipCreateSolidFill(0xFF000000 | bg, &b);
        float px = cx * _scale, py = cy * _scale, pr = r * _scale;
        GdipFillEllipse(_graphics, b, px - pr, py - pr, pr * 2, pr * 2);
        GdipDeleteBrush(b);
        float s = r * 1.42f / 24f * _scale;
        GdipResetWorldTransform(_graphics);
        GdipTranslateWorldTransform(_graphics, px - 12f * s, py - 12f * s, 0);
        GdipScaleWorldTransform(_graphics, s, s, 0);
        nint brush, path = Logos.Get(provider);
        GdipCreateSolidFill(0xFF000000 | mark, &brush);
        GdipFillPath(_graphics, brush, path);
        GdipDeleteBrush(brush);
        GdipResetWorldTransform(_graphics);
    }

    public void ClipX(float from, float to) => GdipSetClipRect(_graphics, Px(from), 0, Math.Max(0, Px(to) - Px(from)), _h, 0);

    public void NoClip() => GdipResetClip(_graphics);

    public void Text(string text, float x, float middle, float w, uint color, Align align = Align.Left) => Add(text, x, middle, w, _normal, color, align);

    public void Small(string text, float x, float middle, float w, uint color, Align align = Align.Left) => Add(text, x, middle, w, _small, color, align);

    public void Strong(string text, float x, float middle, float w, uint color, Align align = Align.Left) => Add(text, x, middle, w, _strong, color, align);

    public void Title(string text, float x, float middle, float w, uint color, Align align = Align.Left) => Add(text, x, middle, w, _title, color, align);

    void Add(string text, float x, float middle, float w, nint font, uint color, Align align)
    {
        RECT box = new() { L = Px(x), R = Px(x + w), T = Px(middle - 14), B = Px(middle + 14) };
        _texts.Add((text, box, font, color, align));
    }

    void Fill(int x, int y, int w, int h, float radius, uint color)
    {
        if (w <= 0 || h <= 0) return;
        nint brush, path = Path(x, y, w, h, radius);
        GdipCreateSolidFill(color, &brush);
        GdipFillPath(_graphics, brush, path);
        GdipDeleteBrush(brush);
        GdipDeletePath(path);
    }

    static nint Path(float x, float y, float w, float h, float radius)
    {
        nint path;
        GdipCreatePath(FillModeWinding, &path);
        float r = Math.Clamp(radius, 0.01f, Math.Max(0.01f, Math.Min(w, h) / 2)), d = 2 * r;
        GdipAddPathArc(path, x, y, d, d, 180, 90);
        GdipAddPathArc(path, x + w - d, y, d, d, 270, 90);
        GdipAddPathArc(path, x + w - d, y + h - d, d, d, 0, 90);
        GdipAddPathArc(path, x, y + h - d, d, d, 90, 90);
        GdipClosePathFigure(path);
        return path;
    }

    public static uint Bgr(uint c) => (c & 0xFF) << 16 | (c & 0xFF00) | (c >> 16 & 0xFF);

    public void Free()
    {
        if (Dc == 0) return;
        SelectObject(Dc, _old);
        DeleteObject(_bitmap);
        DeleteDC(Dc);
        foreach (nint font in (ReadOnlySpan<nint>)[_normal, _small, _strong, _title]) DeleteObject(font);
        Dc = 0;
        _w = _h = 0;
    }
}
