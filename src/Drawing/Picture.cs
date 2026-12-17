using System.Runtime.CompilerServices;

namespace UsageBubbles;

/// <summary>
/// One tracker drawn twice, without liquid and full of it. A frame only blends between the two along the waves,
/// so text, logo and rings are not drawn again until something about the usage changes.
/// </summary>
sealed unsafe class Picture
{
    /// <summary>How strong the colour of the back layer is, compared with the liquid's own colour.</summary>
    const float BackTint = .28f;

    /// <summary>The heights of the two surfaces across the bowl. Only one bowl is drawn at a time, so all pictures share them.</summary>
    static readonly float[] Front = new float[512], Back = new float[512];

    uint[] _dry = [], _wet = [];
    View _view;
    bool _splashed; // drops were drawn last time and have to be wiped
    Bowl _main, _inner;

    /// <summary>The big circle.</summary>
    public ref readonly Bowl Main => ref _main;

    /// <summary>The 5-hour bubble inside it. Its radius is 0 when there is none.</summary>
    public ref readonly Bowl Inner => ref _inner;

    /// <summary>Whether a next frame would look different.</summary>
    public bool Moves => _main.Moves || _inner.Moves || _splashed;

    float Scale => _view.Px / 100f;

    /// <summary>Draws the two still pictures. Needed only when the usage, size, theme or group changes.</summary>
    public void Draw(in View view, in Scene scene)
    {
        int size = view.W * view.H;
        if (_dry.Length != size) (_dry, _wet) = (new uint[size], new uint[size]);
        else
        {
            Array.Clear(_dry);
            Array.Clear(_wet);
        }
        _view = view;
        fixed (uint* p = _dry) Renderer.Draw(p, view, scene, false, out _main, out _inner);
        fixed (uint* p = _wet) Renderer.Draw(p, view, scene, true, out _, out _);
    }

    /// <summary>Writes the whole picture.</summary>
    public void Fill(uint* to, Liquid liquid, Rain rain)
    {
        _dry.AsSpan().CopyTo(new Span<uint>(to, _dry.Length));
        if (_main.Level > 0) Pour(to, _main, _inner, liquid, rain, 0);
        if (_inner.Level > 0) Pour(to, _inner, default, liquid, rain, 1);
        _splashed = rain.Drops.Count > 0 || rain.Spray.Count > 0;
        foreach (var drop in rain.Drops) DrawBall(to, drop.Look);
        foreach (var ball in rain.Spray) DrawBall(to, ball);
    }

    /// <summary>Writes only what moves; everything else is still there from before.</summary>
    public void Pour(uint* to, Liquid liquid, Rain rain)
    {
        if (_splashed || rain.Drops.Count > 0)
        {
            Fill(to, liquid, rain); // drops pass in front of the numbers, so those need restoring
            return;
        }
        if (_main.Moves) Pour(to, _main, _inner, liquid, rain, 0);
        if (_inner.Moves) Pour(to, _inner, default, liquid, rain, 1);
    }

    /// <summary>Writes the liquid of one bowl, leaving out the bubble that lies in front of it.</summary>
    void Pour(uint* to, in Bowl b, in Bowl hole, Liquid liquid, Rain rain, int bowl)
    {
        ref var front = ref liquid.Layers[bowl * 2];
        ref var back = ref liquid.Layers[bowl * 2 + 1];
        float scale = Scale, unit = 100f / _view.Px, r = b.R;

        // the waves are worked out once for a row of points across the bowl
        int n = Math.Min(Front.Length, (int)(2 * r * scale) + 4);
        Surface frontSurface = new(b, front, liquid.Stir, rain.Hits[bowl], false);
        Surface backSurface = new(b, back, liquid.Stir, rain.Hits[bowl], true);
        for (int i = 0; i < n; i++)
        {
            float x = (2f * i / (n - 1) - 1) * r;
            Front[i] = frontSurface.At(x);
            Back[i] = backSurface.At(x);
        }
        float toIndex = (n - 1) / (2 * r);

        // the two layers together give the liquid its full tint
        float frontTint = 1 - (1 - b.Tint) / (1 - BackTint);
        float backShare = 256 * BackTint / b.Tint, frontShare = 256 * frontTint / b.Tint, overlap = 256 * BackTint * frontTint / b.Tint;

        // in a round bowl, tilted liquid is level liquid turned around the bowl's centre, so the amount always stays right
        float frontCos = MathF.Cos(front.Angle), frontSin = MathF.Sin(front.Angle);
        float backCos = MathF.Cos(back.Angle), backSin = MathF.Sin(back.Angle);
        bool full = b.Level >= 100;

        int y0 = Math.Max(0, _view.Top + (int)((b.Cy - r) * scale));
        int y1 = Math.Min(_view.H - 1, _view.Top + (int)((b.Cy + r) * scale));
        fixed (uint* dry = _dry, wet = _wet)
        fixed (float* frontY = Front, backY = Back)
            for (int y = y0; y <= y1; y++)
            {
                float fromTop = (y + .5f - _view.Top) * unit, v = fromTop - b.Cy;
                if (!Span(b, fromTop, out int x0, out int x1)) continue;
                if (!Span(hole, fromTop, out int hole0, out int hole1)) hole0 = int.MaxValue;
                x0 = Math.Max(0, x0);
                x1 = Math.Min(_view.W - 1, x1);
                int row = y * _view.W;
                for (int x = x0; x <= x1; x++)
                {
                    if (x >= hole0 && x <= hole1)
                    {
                        x = hole1;
                        continue;
                    }
                    uint d = dry[row + x], w = wet[row + x];
                    if (d == w) continue;
                    if (full)
                    {
                        to[row + x] = w;
                        continue;
                    }
                    float u = (x + .5f - _view.Left) * unit - 50;
                    int fi = Math.Clamp((int)((u * frontCos + v * frontSin + r) * toIndex + .5f), 0, n - 1);
                    int bi = Math.Clamp((int)((u * backCos + v * backSin + r) * toIndex + .5f), 0, n - 1);
                    float inFront = Math.Clamp((v * frontCos - u * frontSin - frontY[fi]) * scale + .5f, 0, 1);
                    float inBack = Math.Clamp((v * backCos - u * backSin - backY[bi]) * scale + .5f, 0, 1);
                    uint amount = (uint)(backShare * inBack + frontShare * inFront - overlap * inFront * inBack + .5f);
                    to[row + x] = amount == 0 ? d : amount >= 256 ? w : Mix(d, w, amount);
                }
            }
    }

    /// <summary>The first and last pixel of a bowl on one row. Returns false when the row misses it.</summary>
    bool Span(in Bowl b, float fromTop, out int first, out int last)
    {
        float v = fromTop - b.Cy, half = b.R * b.R - v * v;
        first = last = 0;
        if (b.R <= 0 || half <= 0) return false;
        half = MathF.Sqrt(half);
        first = _view.Left + (int)MathF.Ceiling((50 - half) * Scale - .5f);
        last = _view.Left + (int)MathF.Floor((50 + half) * Scale - .5f);
        return true;
    }

    /// <summary>Draws a round drop in the liquid's full colour. A falling one gets a tail that grows with its speed.</summary>
    void DrawBall(uint* to, in Rain.Ball p)
    {
        ref readonly var b = ref p.Bowl == 0 ? ref _main : ref _inner;
        if (b.R == 0 || p.Size <= 0) return;
        float scale = Scale, unit = 100f / _view.Px, r = p.Size;
        float tip = p.Tail < .2f ? r : r + p.Tail;  // from the middle of the ball to the end of its tail
        float side = MathF.Sqrt(tip * tip - r * r); // the length of the tail's straight edges
        float hole = p.Bowl == 0 ? _inner.Edge : 0;
        var (badge, badgeR) = Renderer.BadgePlace(_view.Dip);
        badgeR += Renderer.BadgeGap;
        uint color = 0xFF000000 | b.Color;

        int x0 = Math.Max(0, _view.Left + (int)((50 + p.X - r) * scale) - 1);
        int x1 = Math.Min(_view.W - 1, _view.Left + (int)((50 + p.X + r) * scale) + 1);
        int y0 = Math.Max(0, _view.Top + (int)((b.Cy + p.Y - tip) * scale) - 1);
        int y1 = Math.Min(_view.H - 1, _view.Top + (int)((b.Cy + p.Y + r) * scale) + 1);
        for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                float u = (x + .5f - _view.Left) * unit, v = (y + .5f - _view.Top) * unit;
                if (!Within(u - 50, v - b.Cy, b.R)) continue;
                // behind the 5-hour bubble and the logo
                if (Within(u - 50, v - _inner.Cy, hole) || Within(u - badge, v - badge, badgeR)) continue;

                float dx = MathF.Abs(u - 50 - p.X), dy = v - b.Cy - p.Y;
                float cover = (r - MathF.Sqrt(dx * dx + dy * dy)) * scale + .5f;
                if (side > 0 && -dy > r * r / tip) cover = MathF.Max(cover, ((tip + dy) * r - dx * side) / tip * scale + .5f);
                if (cover <= 0) continue;
                ref uint pixel = ref to[y * _view.W + x];
                pixel = Mix(pixel, color, (uint)(MathF.Min(1, cover) * 256));
            }
    }

    static bool Within(float x, float y, float radius) => x * x + y * y < radius * radius;

    /// <summary>Blends two colours; an amount of 0 gives the first and 256 the second. Works on two channels at a time.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static uint Mix(uint from, uint to, uint amount)
    {
        const uint pair = 0xFF00FF;
        uint rest = 256 - amount;
        uint redBlue = (from & pair) * rest + (to & pair) * amount >> 8 & pair;
        uint alphaGreen = (from >> 8 & pair) * rest + (to >> 8 & pair) * amount & ~pair;
        return redBlue | alphaGreen;
    }
}
