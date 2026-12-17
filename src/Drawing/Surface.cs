namespace UsageBubbles;

/// <summary>The height of one wave layer in its bowl's own tilted space: the resting waves plus whatever the drops stirred up.</summary>
readonly struct Surface
{
    const float RingSpeed = 58; // units a second
    readonly float _level, _amp, _k, _phase; // the resting waves: height, size, width and position
    readonly float _late, _ripple, _small;   // how a splash shows: delay in seconds, strength, and scale in small bowls
    readonly List<Rain.Hit> _hits;

    /// <summary>Prepares one layer. The back one has slightly higher, longer waves and feels a splash later and less.</summary>
    public Surface(in Bowl b, in Liquid.Layer layer, float stir, List<Rain.Hit> hits, bool back)
    {
        float r = b.R, deep = b.Level / 50 * r;
        _level = r - deep;
        _amp = MathF.Min(r * (.07f * b.Tall + .035f * stir), MathF.Min(deep, 2 * r - deep) * .4f) * (back ? 1.15f : 1);
        _k = (back ? 2.9f : 4) / r;
        _phase = layer.Phase;
        _hits = hits;
        _late = back ? .05f : 0;
        _small = MathF.Min(1, r / 34);
        _ripple = _small * b.Tall * (back ? .6f : 1) * MathF.Min(1, deep / 8);
    }

    /// <summary>The height at a distance from the middle, measured downwards from the bowl's centre.</summary>
    public float At(float x)
    {
        float y = _level + _amp * (.84f * MathF.Sin(_k * x + _phase) + .16f * MathF.Sin(_k * 1.7f * x - _phase * .8f));
        for (int i = 0; i < _hits.Count; i++)
        {
            var h = _hits[i];
            float t = h.T - _late;
            if (t > 0) y += Ripple(MathF.Abs(x - h.X), t) * h.Power * _ripple;
        }
        return y;
    }

    /// <summary>What one drop does: a dent that springs back up as a small peak, and a ring running outwards.</summary>
    float Ripple(float x, float t)
    {
        float wide = x / (_small * (4 + 9 * t)), far = x - RingSpeed * _small * t, near = far / (_small * 8);
        float dent = 9.5f * MathF.Exp(-t / .24f - wide * wide) * MathF.Cos(t * MathF.Tau / .36f) * MathF.Min(1, t / .03f);
        float ring = 3 * MathF.Exp(-t / .5f - near * near) * MathF.Cos(far * .5f / _small) * MathF.Min(1, t / .1f);
        return dent + ring;
    }
}
