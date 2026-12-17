namespace UsageBubbles;

/// <summary>
/// Every rise in usage falls into its bubble as a drop. A bigger rise is a bigger drop, and the number changes when it lands.
/// Like the liquid this is faked: balls under gravity, plus a ripple formula for the surface. Units are the renderer's 100 x 100 space,
/// with positions measured from the middle of the bubble.
/// </summary>
sealed class Rain
{
    const float Gravity = 560, Forming = .26f; // the drop first swells at the rim for this many seconds

    /// <summary>A place where a drop landed, and how many seconds ago.</summary>
    public struct Hit { public float X, T, Power; }

    /// <summary>A round piece of liquid in the air. Bowl 0 is the big circle, 1 the 5-hour bubble.</summary>
    public struct Ball { public int Bowl; public float X, Y, Vx, Vy, Size, Tail, T; }

    /// <summary>A drop on its way down.</summary>
    public sealed class Drop
    {
        public required int Bowl;

        /// <summary>Whether the 5-hour limit rises when it lands, instead of the weekly one.</summary>
        public required bool Five;

        /// <summary>The limit's new value.</summary>
        public required Limit To;

        public float X, Y, V, T, Size, Grow, Power;

        /// <summary>How it looks right now.</summary>
        public Ball Look => new()
        {
            Bowl = Bowl, X = X, Y = Y, Size = Size * Grow, Tail = MathF.Min(Size * 1.5f, V * .016f)
        };
    }

    /// <summary>The ripples in each bowl.</summary>
    public readonly List<Hit>[] Hits = [[], []];

    public readonly List<Drop> Drops = [];
    public readonly List<Ball> Spray = [];

    /// <summary>Whether anything is still falling, splashing or rippling.</summary>
    public bool Busy => Drops.Count > 0 || Spray.Count > 0 || Hits[0].Count > 0 || Hits[1].Count > 0;

    /// <summary>A random number around 0, spread over the given width.</summary>
    static float Random(float spread) => (System.Random.Shared.NextSingle() - .5f) * spread;

    /// <summary>
    /// A random place along the top from which a drop reaches the liquid: not onto the 5-hour bubble, not behind the logo, not onto the wall.
    /// </summary>
    internal static float Start(in Bowl b, in Bowl inner, float size)
    {
        float level = b.R - b.Level / 50 * b.R, halfSurface = MathF.Sqrt(MathF.Max(0, b.R * b.R - level * level));
        float reach = MathF.Max(2, MathF.Min(b.R * .78f, halfSurface - size - 1));
        float edge = inner.R > 0 ? inner.Edge + size : 0;
        var (badge, badgeR) = Renderer.BadgePlace(b.Tall > 1 ? 0 : Renderer.BigFrom);
        for (int i = 0; i < 40; i++)
        {
            float x = Random(2 * reach);
            if (MathF.Abs(x) < edge && b.Cy + level > inner.Cy - MathF.Sqrt(edge * edge - x * x)) continue;
            float bx = 50 + x - badge, by = b.Cy + level - badge;
            if (MathF.Sqrt(bx * bx + by * by) < badgeR + Renderer.BadgeGap + size) continue;
            return x;
        }
        return inner.R > 0 ? -MathF.Min(inner.R + 5 + size, b.R - 6) : 0;
    }

    /// <summary>Lets a drop fall for a limit that rose by this many percent.</summary>
    public void Add(int bowl, bool five, Limit to, double rise, in Bowl main, in Bowl inner)
    {
        ref readonly var b = ref bowl == 0 ? ref main : ref inner;
        float amount = (float)Math.Min(1, rise);
        float size = (2.7f + 1.1f * amount) * MathF.Min(1, .45f + b.R / 85) * b.Tall;
        Drops.Add(new()
        {
            Bowl = bowl, Five = five, To = to, X = Start(b, bowl == 0 ? inner : default, size), Size = size, Power = .55f + .45f * amount
        });
    }

    /// <summary>Moves everything on by dt seconds and puts the drops that landed in the list.</summary>
    public void Step(float dt, Liquid l, in Bowl main, in Bowl inner, List<Drop> landed)
    {
        foreach (var hits in Hits)
            for (int i = hits.Count - 1; i >= 0; i--)
            {
                var h = hits[i];
                h.T += dt;
                if (h.T >= 1.6f) hits.RemoveAt(i);
                else hits[i] = h;
            }

        for (int i = 0; i < Drops.Count; i++)
        {
            var d = Drops[i];
            ref readonly var b = ref d.Bowl == 0 ? ref main : ref inner;
            if (b.R > 0)
            {
                d.T += dt;
                if (d.T < Forming)
                {
                    float g = d.T / Forming, rim = -MathF.Sqrt(MathF.Max(0, (b.R - 1) * (b.R - 1) - d.X * d.X));
                    d.Grow = 1 - (1 - g) * (1 - g);
                    d.Y = rim - d.Size + d.Size * 1.9f * g * g;
                }
                else
                {
                    d.Grow = 1;
                    d.V += Gravity * dt;
                    d.Y += d.V * dt;
                }
                var (u, y) = Level(d.Bowl, b, l, d.X);
                if (d.Y + d.Size * .6f < y || d.T < Forming * .6f) continue;
                Splash(d, b, l, u, y);
            }
            Drops.RemoveAt(i--); // also when its bubble has gone, for example because the 5-hour limit was switched off
            landed.Add(d);
        }

        for (int i = Spray.Count - 1; i >= 0; i--)
        {
            var p = Spray[i];
            ref readonly var b = ref p.Bowl == 0 ? ref main : ref inner;
            p.T += dt;
            p.Vy += Gravity * dt;
            p.X += p.Vx * dt;
            p.Y += p.Vy * dt;
            bool outside = p.X * p.X + p.Y * p.Y >= b.R * b.R; // also when its bubble has gone
            bool done = outside || p.T >= .9f || p.Vy > 0 && p.Y > Level(p.Bowl, b, l, p.X).Y;
            if (done) Spray.RemoveAt(i);
            else Spray[i] = p;
        }
    }

    /// <summary>Starts the ripple and throws up the spray.</summary>
    void Splash(Drop d, in Bowl b, Liquid l, float u, float y)
    {
        Hits[d.Bowl].Add(new() { X = u, Power = d.Power });
        l.Stir = MathF.Min(1, l.Stir + .22f * d.Power);
        float speed = MathF.Sqrt(Math.Clamp(d.V / 230, .25f, 1)) * MathF.Min(1, .5f + b.R / 94);
        int n = d.Power > .8f ? 7 : 5;
        for (int j = 0; j < n; j++)
        {
            // uneven on purpose: most go up, a few fly wide, big ones stay low
            float side = ((j + .5f + Random(1)) / n - .5f) * 2, small = .5f + Random(1);
            float lift = (55 + 85 * small * (1 - .45f * MathF.Abs(side)) + 10 + Random(20)) * speed * (.75f + .25f * d.Power);
            Spray.Add(new()
            {
                Bowl = d.Bowl, X = d.X + side * d.Size, Y = y - 1.75f + Random(1.5f),
                Vx = (side * 46 + Random(22)) * speed, Vy = -lift, Size = d.Size * (.5f - .28f * small)
            });
        }
    }

    /// <summary>
    /// Where the front surface is above a point x to the side of the middle: along the tilted surface, and straight down the screen.
    /// </summary>
    (float U, float Y) Level(int bowl, in Bowl b, Liquid l, float x)
    {
        ref var layer = ref l.Layers[bowl * 2];
        var w = new Surface(b, layer, l.Stir, Hits[bowl], false);
        float c = MathF.Cos(layer.Angle), s = MathF.Sin(layer.Angle), u = (x + w.At(x) * s) / c;
        return (u, u * s + w.At(u) * c);
    }
}
