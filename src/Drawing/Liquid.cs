namespace UsageBubbles;

/// <summary>A circle that holds liquid, in the renderer's 100 x 100 space.</summary>
struct Bowl
{
    /// <summary>The height of its centre. Bowls are always in the middle from left to right.</summary>
    public float Cy;

    /// <summary>The radius, without and with the gap around it.</summary>
    public float R, Edge;

    /// <summary>How strong the liquid's colour is, from 0 to 1.</summary>
    public float Tint;

    /// <summary>Makes the waves and drops of small trackers bigger, so they still show.</summary>
    public float Tall;

    /// <summary>How full it is, in percent.</summary>
    public float Level;

    /// <summary>The colour of the liquid as 0xRRGGBB.</summary>
    public uint Color;

    /// <summary>Only a bowl that is neither empty nor full has a surface that can move.</summary>
    public readonly bool Moves => Level is > 0 and < 100;
}

/// <summary>
/// How the liquid of one tracker swings. It is faked: each bubble has a front and a back layer, and each layer is one angle and a wavy line.
/// The liquid is dragged along by the bowl but lags a moment behind it. That lag, not every jerk of the mouse, is what tilts it.
/// </summary>
sealed class Liquid
{
    const float Lag = .13f;       // seconds the liquid needs to catch up with the bowl
    const float MaxTilt = .4f;    // radians (23 degrees); fast moves approach this smoothly
    const float FullPush = 1500;  // speed difference, in unscaled pixels a second, that counts as a hard push

    /// <summary>One of the two sheets of liquid in a bowl: its lean, how fast that changes, and how far its waves have travelled.</summary>
    public struct Layer { public float Angle, Speed, Phase; }

    // front and back of the big circle, then of the 5-hour bubble. The back layer is heavier: it swings slower and less,
    // and its waves travel the other way. The smaller bowl swings a little faster
    static readonly (float Speed, float Push, float Damping, float Wave)[] Kinds =
        [(1, 1, .27f, 1.5f), (.84f, .78f, .3f, -1.1f), (1.18f, .9f, .3f, 1.7f), (1, .7f, .33f, -1.25f)];
    static int _count;

    public readonly Layer[] Layers = new Layer[4];

    /// <summary>How rough the surface is, from 0 to 1.</summary>
    public float Stir;

    float _vx, _vy; // the liquid's own speed

    public Liquid()
    {
        int n = _count++;
        for (int i = 0; i < 4; i++) Layers[i].Phase = n * 1.9f + i * 2.4f;
    }

    /// <summary>Whether the liquid has not come to rest yet.</summary>
    public bool Busy
    {
        get
        {
            if (Stir > .02f) return true;
            foreach (ref var l in Layers.AsSpan())
                if (MathF.Abs(l.Angle) > .006f || MathF.Abs(l.Speed) > .05f) return true;
            return false;
        }
    }

    /// <summary>Moves the liquid on by dt seconds, in which the bowl travelled (dx, dy) unscaled pixels.</summary>
    public void Flow(float dx, float dy, int size, float dt)
    {
        float ux = dx / dt, uy = dy / dt, catchUp = 1 - MathF.Exp(-dt / Lag);
        float px = (ux - _vx) * (1 - catchUp), py = (uy - _vy) * (1 - catchUp);
        _vx += (ux - _vx) * catchUp;
        _vy += (uy - _vy) * catchUp;
        float lean = MaxTilt * MathF.Tanh(px / FullPush);
        float shake = MathF.Tanh(MathF.Sqrt(px * px + py * py) / FullPush);
        Stir += (shake - Stir) * (1 - MathF.Exp(-dt * (shake > Stir ? 9 : 1.8f))); // waves grow quickly and die down slowly

        // smaller bowls swing faster, like a shorter pendulum
        float swing = Math.Clamp(8.5f * MathF.Sqrt(80f / size), 7.5f, 11);
        int steps = Math.Max(1, (int)MathF.Ceiling(dt / .006f));
        float h = dt / steps;
        bool waves = !Motion.Still || Busy;
        for (int i = 0; i < 4; i++)
        {
            ref var l = ref Layers[i];
            var k = Kinds[i];
            float w = swing * k.Speed;
            for (int s = 0; s < steps; s++) // a damped spring that pulls towards the lean
            {
                l.Speed += (w * w * (k.Push * lean - l.Angle) - 2 * k.Damping * w * l.Speed) * h;
                l.Angle += l.Speed * h;
            }
            if (waves) l.Phase = (l.Phase + k.Wave * (1 + .35f * Stir) * dt) % (MathF.Tau * 5); // both wave terms repeat after five turns
        }
    }
}
