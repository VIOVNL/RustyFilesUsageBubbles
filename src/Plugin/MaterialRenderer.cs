namespace UsageBubbles;

/// <summary>
/// Paints the island's backdrop from what is actually behind it: the plugin captures the screen rectangle behind the island (its own
/// window is excluded from capture), blurs and tints it for the chosen RustyFiles material (Glass, Mica, Mica Alt, Acrylic), and
/// draws it inside an anti-aliased rounded pill. Solid, and the fallback when capture is unavailable, paint the theme fill instead.
/// </summary>
sealed unsafe class MaterialRenderer
{
    int _w, _h, _sw, _sh;
    uint[] _small = [], _tmp = [], _bg = [];
    bool _toneDark = true, _hasTone;

    /// <summary>The last captured background has been processed and can be drawn at the current size.</summary>
    public bool Ready { get; private set; }

    public void Invalidate() { Ready = false; _hasTone = false; }

    public void Ensure(int w, int h)
    {
        if (_w == w && _h == h) return;
        _w = w;
        _h = h;
        _sw = Math.Max(1, (w + 1) / 2);
        _sh = Math.Max(1, (h + 1) / 2);
        _small = new uint[_sw * _sh];
        _tmp = new uint[_sw * _sh];
        _bg = new uint[w * h];
        Ready = false;
    }

    /// <summary>
    /// Takes the captured rectangle (32-bit BI_RGB: bytes B,G,R,X per pixel) and turns it into the blurred, tinted backdrop for
    /// `look`. The blur runs on a half-resolution copy (cheap at island sizes) with three box passes, then bilinear upsampling.
    /// </summary>
    public void Process(uint* src, int w, int h, RustyLook look, float dpiScale)
    {
        Ensure(w, h);
        if (look.Material == IslandMaterial.Solid) { Ready = false; _hasTone = false; return; }

        // 2 x 2 box downsample to _small (packed 0x00RRGGBB)
        for (int sy = 0; sy < _sh; sy++)
        {
            int y0 = sy * 2, y1 = Math.Min(h, y0 + 2);
            for (int sx = 0; sx < _sw; sx++)
            {
                int x0 = sx * 2, x1 = Math.Min(w, x0 + 2);
                int r = 0, g = 0, b = 0, n = 0;
                for (int y = y0; y < y1; y++)
                {
                    int row = y * w;
                    for (int x = x0; x < x1; x++)
                    {
                        uint p = src[row + x];
                        b += (int)(p & 0xFF);
                        g += (int)((p >> 8) & 0xFF);
                        r += (int)((p >> 16) & 0xFF);
                        n++;
                    }
                }
                _small[sy * _sw + sx] = (uint)(((r / n) << 16) | ((g / n) << 8) | (b / n));
            }
        }

        // Frosted blur: three box passes (close to a Gaussian) with a radius that follows the Dock's side-island scale.
        float sideUnit = look.SideUnitPx(dpiScale);
        int blurPx = Math.Max(2, (int)MathF.Round(look.BlurUnits * sideUnit, MidpointRounding.AwayFromZero));
        int radius = Math.Clamp((blurPx + 1) / 2, 1, 14);
        BoxBlur(_small, _tmp, _sw, _sh, radius, 3);

        // Upsample, tone/tint and keep a little saturation so colours behind show through the glass.
        // Adaptive tone: like the Dock's glass, the island turns to its light look over a bright backdrop and its dark look over a
        // dark one (unless the app theme is being followed, where the palette is fixed).
        bool adaptive = look.AdaptiveTone && !look.FollowsAppTheme;
        bool darkTone = look.Dark;
        if (adaptive)
        {
            float sum = 0f; int count = 0;
            for (int i = 0; i < _small.Length; i++)
            {
                uint p = _small[i];
                sum += 0.2126f * ((p >> 16) & 0xFF) + 0.7152f * ((p >> 8) & 0xFF) + 0.0722f * (p & 0xFF);
                count++;
            }
            float avg = count > 0 ? sum / count / 255f : 0f;
            darkTone = avg < 0.52f;
        }
        _toneDark = darkTone;
        _hasTone = adaptive;
        uint tint = adaptive ? (darkTone ? 0x101013u : 0xF7F7FAu) : look.MaterialTintRgb;
        float tr = ((tint >> 16) & 0xFF) / 255f, tg = ((tint >> 8) & 0xFF) / 255f, tb = (tint & 0xFF) / 255f;
        float mix = adaptive ? MaterialTint(look.Material, darkTone) : look.MaterialTint;
        float sat = look.Material switch
        {
            IslandMaterial.Glass => 1.14f,
            IslandMaterial.MicaAlt => 1.08f,
            IslandMaterial.Acrylic => 1.05f,
            _ => 1.0f
        };
        for (int y = 0; y < h; y++)
        {
            float fy = Math.Clamp((y + 0.5f) / 2f - 0.5f, 0f, _sh - 1f);
            int iy0 = (int)fy, iy1 = Math.Min(_sh - 1, iy0 + 1);
            float wy = fy - iy0;
            for (int x = 0; x < w; x++)
            {
                float fx = Math.Clamp((x + 0.5f) / 2f - 0.5f, 0f, _sw - 1f);
                int ix0 = (int)fx, ix1 = Math.Min(_sw - 1, ix0 + 1);
                float wx = fx - ix0;
                uint p00 = _small[iy0 * _sw + ix0], p01 = _small[iy0 * _sw + ix1];
                uint p10 = _small[iy1 * _sw + ix0], p11 = _small[iy1 * _sw + ix1];
                float r = ((p00 >> 16) & 0xFF) * (1 - wx) + ((p01 >> 16) & 0xFF) * wx;
                float g = ((p00 >> 8) & 0xFF) * (1 - wx) + ((p01 >> 8) & 0xFF) * wx;
                float b = (p00 & 0xFF) * (1 - wx) + (p01 & 0xFF) * wx;
                r = (r * (1 - wy) + (((p10 >> 16) & 0xFF) * (1 - wx) + ((p11 >> 16) & 0xFF) * wx) * wy) / 255f;
                g = (g * (1 - wy) + (((p10 >> 8) & 0xFF) * (1 - wx) + ((p11 >> 8) & 0xFF) * wx) * wy) / 255f;
                b = (b * (1 - wy) + ((p10 & 0xFF) * (1 - wx) + (p11 & 0xFF) * wx) * wy) / 255f;
                // saturation around luma
                float luma = 0.2126f * r + 0.7152f * g + 0.0722f * b;
                r = Math.Clamp(luma + (r - luma) * sat, 0f, 1f);
                g = Math.Clamp(luma + (g - luma) * sat, 0f, 1f);
                b = Math.Clamp(luma + (b - luma) * sat, 0f, 1f);
                // tint towards the RustyFiles palette colour
                r = r * (1 - mix) + tr * mix;
                g = g * (1 - mix) + tg * mix;
                b = b * (1 - mix) + tb * mix;
                _bg[y * w + x] = ((uint)(r * 255f + 0.5f) << 16) | ((uint)(g * 255f + 0.5f) << 8) | (uint)(b * 255f + 0.5f);
            }
        }
        Ready = true;
    }

    /// <summary>Tint strength of a material in the dark or light look.</summary>
    public static float MaterialTint(IslandMaterial m, bool dark) => m switch
    {
        IslandMaterial.Glass => dark ? 0.26f : 0.34f,
        IslandMaterial.Acrylic => dark ? 0.38f : 0.45f,
        IslandMaterial.Mica => dark ? 0.56f : 0.62f,
        IslandMaterial.MicaAlt => dark ? 0.46f : 0.54f,
        _ => 1.0f
    };

    /// <summary>Draws the rounded island background (premultiplied ARGB) into `dst`: captured material or solid/fallback fill, plus rim and sheen.</summary>
    public void Draw(uint* dst, int w, int h, RustyLook look, float dpiScale, int radius, bool useCaptured, float opacity)
    {
        float halfW = w / 2f, halfH = h / 2f;
        float r = Math.Clamp(radius, 0f, Math.Min(halfW, halfH));
        float innerW = Math.Max(0f, halfW - r), innerH = Math.Max(0f, halfH - r);
        float rimW = Math.Max(1f, 1.2f * look.SideUnitPx(dpiScale));
        bool captured = useCaptured && Ready && look.Material != IslandMaterial.Solid;
        bool toneDark = captured && _hasTone ? _toneDark : look.Dark;
        float matAlpha = captured ? opacity : look.FallbackAlpha;
        uint tint = look.FillRgb;
        float tr = ((tint >> 16) & 0xFF) / 255f, tg = ((tint >> 8) & 0xFF) / 255f, tb = (tint & 0xFF) / 255f;

        float rimStrength = look.Material switch
        {
            IslandMaterial.Glass => toneDark ? 0.34f : 0.18f,
            IslandMaterial.MicaAlt => toneDark ? 0.24f : 0.14f,
            IslandMaterial.Acrylic => toneDark ? 0.22f : 0.13f,
            IslandMaterial.Mica => toneDark ? 0.19f : 0.12f,
            _ => toneDark ? 0.15f : 0.10f
        };
        float rimTarget = toneDark ? 1f : 0f;
        float shadeStrength = toneDark ? 0.10f : 0.06f;

        for (int y = 0; y < h; y++)
        {
            float py = y + 0.5f - halfH;
            float qy = MathF.Abs(py) - innerH;
            float top = 1f - (y + 0.5f) / h; // 1 at the top, 0 at the bottom
            float bottom = 1f - (h - (y + 0.5f)) / h;
            for (int x = 0; x < w; x++)
            {
                float px = x + 0.5f - halfW;
                float qx = MathF.Abs(px) - innerW;
                float ox = MathF.Max(qx, 0f), oy = MathF.Max(qy, 0f);
                float dist = MathF.Sqrt(ox * ox + oy * oy) + MathF.Min(MathF.Max(qx, qy), 0f) - r; // signed distance, negative inside
                float cov = Math.Clamp(0.5f - dist, 0f, 1f);
                if (cov <= 0f) continue;

                float cr, cg, cb;
                if (captured)
                {
                    uint p = _bg[y * w + x];
                    cr = ((p >> 16) & 0xFF) / 255f;
                    cg = ((p >> 8) & 0xFF) / 255f;
                    cb = (p & 0xFF) / 255f;
                }
                else
                {
                    cr = tr; cg = tg; cb = tb;
                }

                // only a quiet inner shade at the bottom; no white wash across the interior, so the pill stays as dark as the
                // Dock's own glass and catches light only along its rim
                float shade = shadeStrength * Math.Clamp(bottom / 0.28f, 0f, 1f);
                cr *= 1f - shade; cg *= 1f - shade; cb *= 1f - shade;

                // bright rim just inside the edge, strongest and a little wider at the top, like a glass edge
                float bandTop = rimW * (0.75f + 0.65f * top);
                float band = Math.Clamp(1f + dist / bandTop, 0f, 1f);
                if (band > 0f)
                {
                    float ra = band * rimStrength * (0.50f + 0.50f * top) * cov;
                    cr += (rimTarget - cr) * ra;
                    cg += (rimTarget - cg) * ra;
                    cb += (rimTarget - cb) * ra;
                }

                float a = cov * matAlpha;
                uint A = (uint)Math.Clamp((int)(a * 255f + 0.5f), 0, 255);
                uint R = (uint)Math.Clamp((int)(cr * a * 255f + 0.5f), 0, 255);
                uint G = (uint)Math.Clamp((int)(cg * a * 255f + 0.5f), 0, 255);
                uint B = (uint)Math.Clamp((int)(cb * a * 255f + 0.5f), 0, 255);
                dst[y * w + x] = (A << 24) | (R << 16) | (G << 8) | B;
            }
        }
    }

    /// <summary>
    /// Rebuilds a width-x-height backdrop from the strips captured just left and right of the island (each `strip` pixels wide):
    /// every row is interpolated between the average colours of its left and right strip. Those strips are real screen pixels in the
    /// Dock's gap, so the plugin never needs to capture or hide its own window, and gradients in the Windows behind are kept per row.
    /// </summary>
    public static void Reconstruct(uint* captured, int capW, int w, int h, int strip, uint* output)
    {
        strip = Math.Clamp(strip, 1, Math.Max(1, (capW - w) / 2));
        for (int y = 0; y < h; y++)
        {
            int row = y * capW;
            int lr = 0, lg = 0, lb = 0, rr = 0, rg = 0, rb = 0;
            for (int x = 0; x < strip; x++)
            {
                uint lp = captured[row + x];
                lb += (int)(lp & 0xFF); lg += (int)((lp >> 8) & 0xFF); lr += (int)((lp >> 16) & 0xFF);
                uint rp = captured[row + strip + w + x];
                rb += (int)(rp & 0xFF); rg += (int)((rp >> 8) & 0xFF); rr += (int)((rp >> 16) & 0xFF);
            }
            float lfr = (float)lr / strip, lfg = (float)lg / strip, lfb = (float)lb / strip;
            float rfr = (float)rr / strip, rfg = (float)rg / strip, rfb = (float)rb / strip;
            int o = y * w;
            for (int x = 0; x < w; x++)
            {
                float t = (x + 0.5f) / w;
                float r = lfr + (rfr - lfr) * t, g = lfg + (rfg - lfg) * t, b = lfb + (rfb - lfb) * t;
                output[o + x] = ((uint)(r + 0.5f) << 16) | ((uint)(g + 0.5f) << 8) | (uint)(b + 0.5f);
            }
        }
    }

    /// <summary>Separable box blur on packed RGB, repeated `passes` times (edges clamped).</summary>
    static void BoxBlur(uint[] buf, uint[] tmp, int w, int h, int radius, int passes)
    {
        int n = 2 * radius + 1;
        for (int pass = 0; pass < passes; pass++)
        {
            // horizontal: buf -> tmp
            for (int y = 0; y < h; y++)
            {
                int row = y * w, sr = 0, sg = 0, sb = 0;
                for (int k = -radius; k <= radius; k++)
                {
                    uint p = buf[row + Math.Clamp(k, 0, w - 1)];
                    sr += (int)((p >> 16) & 0xFF); sg += (int)((p >> 8) & 0xFF); sb += (int)(p & 0xFF);
                }
                for (int x = 0; x < w; x++)
                {
                    tmp[row + x] = (uint)(((sr / n) << 16) | ((sg / n) << 8) | (sb / n));
                    uint outP = buf[row + Math.Clamp(x - radius, 0, w - 1)];
                    uint inP = buf[row + Math.Clamp(x + radius + 1, 0, w - 1)];
                    sr += (int)((inP >> 16) & 0xFF) - (int)((outP >> 16) & 0xFF);
                    sg += (int)((inP >> 8) & 0xFF) - (int)((outP >> 8) & 0xFF);
                    sb += (int)(inP & 0xFF) - (int)(outP & 0xFF);
                }
            }
            // vertical: tmp -> buf
            for (int x = 0; x < w; x++)
            {
                int sr = 0, sg = 0, sb = 0;
                for (int k = -radius; k <= radius; k++)
                {
                    uint p = tmp[Math.Clamp(k, 0, h - 1) * w + x];
                    sr += (int)((p >> 16) & 0xFF); sg += (int)((p >> 8) & 0xFF); sb += (int)(p & 0xFF);
                }
                for (int y = 0; y < h; y++)
                {
                    buf[y * w + x] = (uint)(((sr / n) << 16) | ((sg / n) << 8) | (sb / n));
                    uint outP = tmp[Math.Clamp(y - radius, 0, h - 1) * w + x];
                    uint inP = tmp[Math.Clamp(y + radius + 1, 0, h - 1) * w + x];
                    sr += (int)((inP >> 16) & 0xFF) - (int)((outP >> 16) & 0xFF);
                    sg += (int)((inP >> 8) & 0xFF) - (int)((outP >> 8) & 0xFF);
                    sb += (int)(inP & 0xFF) - (int)(outP & 0xFF);
                }
            }
        }
    }
}
