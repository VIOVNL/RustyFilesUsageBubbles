using System.Runtime.CompilerServices;

namespace UsageBubbles;

/// <summary>Windows' "show animations" switch, for the wave drawing UsageBubbles shares.</summary>
static class Motion
{
    public static bool Still { get; set; }
}

/// <summary>One account's shared poller source and its place in the settings' tracker list.</summary>
sealed class TrackerRuntime(TrackerConfig config, Source source, int index)
{
    public TrackerConfig Config { get; } = config;
    public Source Source { get; } = source;
    public int Index { get; } = index;

    /// <summary>What the poller last posted for this tracker (poller thread only).</summary>
    public Look LastLook;
}

/// <summary>
/// One account's bubble on one island. The drawing and liquid animation are UsageBubbles' own (Renderer, Picture, Liquid, Rain);
/// this class only fits them into a small square buffer and tells that buffer where the island wants it.
/// </summary>
sealed unsafe class BubbleState
{
    const double SmallestRise = .05; // percent; smaller ones are rounding, as in UsageBubbles' TrackerWindow

    public readonly TrackerRuntime Tracker;
    public int Px { get; private set; }
    public int Dip { get; private set; }

    readonly Picture _picture = new();
    readonly Liquid _liquid = new();
    readonly Rain _rain = new();
    static readonly List<Rain.Drop> Landed = [];

    Reading _last, _shown;
    uint[] _buffer = [];
    View _view;
    Settings _settings;
    bool _dark;
    bool _drawn;
    float _x = float.NaN, _y;

    public BubbleState(TrackerRuntime tracker, int px, int dip, Settings settings, bool dark)
    {
        Tracker = tracker;
        _last = _shown = tracker.Source.Current;
        _settings = settings;
        _dark = dark;
        Configure(px, dip, settings, dark);
    }

    /// <summary>Changes the bubble's pixel/dip size or its colours; redraws the still picture when anything differs.</summary>
    public void Configure(int px, int dip, Settings settings, bool dark)
    {
        var old = _settings;
        bool resized = px != Px || dip != Dip;
        bool recoloured = dark != _dark || old.ShowFiveHour != settings.ShowFiveHour || old.SwapLimits != settings.SwapLimits || old.OrangeFrom != settings.OrangeFrom
            || old.RedFrom != settings.RedFrom || old.Green != settings.Green || old.Orange != settings.Orange || old.Red != settings.Red;
        Px = px;
        Dip = dip;
        _settings = settings;
        _dark = dark;
        if (px <= 0) return;
        if (resized || recoloured || !_drawn || _buffer.Length != px * px)
        {
            if (_buffer.Length != px * px) _buffer = new uint[px * px];
            _view = new View(px, px, 0, 0, px, dip, Slice.Alone);
            RedrawAll();
        }
    }

    /// <summary>Draws the two still pictures and fills the bubble's buffer (the full redraw path).</summary>
    void RedrawAll()
    {
        if (Px <= 0 || _buffer.Length != Px * Px) return;
        _picture.Draw(_view, new Scene(Tracker.Config.Provider, _shown, Tracker.Config.Name, _settings, _dark, DateTimeOffset.UtcNow));
        fixed (uint* buf = _buffer) _picture.Fill(buf, _liquid, _rain);
        _drawn = true;
    }

    /// <summary>A new reading arrived from the poller. New usage makes a drop fall and land before the number changes, as in UsageBubbles.</summary>
    public bool UsageChanged()
    {
        if (Px <= 0) return false;
        var next = Tracker.Source.Current;
        var now = DateTimeOffset.UtcNow;
        bool weekFalls = Falls(false, _last.Week, next.Week), fiveFalls = Falls(true, _last.Five, next.Five);
        _shown = next with
        {
            Week = weekFalls ? _shown.Week : next.Week,
            Five = fiveFalls ? _shown.Five : next.Five
        };
        _last = next;
        RedrawAll();
        return _rain.Busy;

        bool Falls(bool five, Limit? before, Limit? after)
        {
            double rise = before is { } b && after is { } a ? a.At(now).Level - b.At(now).Level : 0;
            bool waiting = _rain.Drops.Exists(d => d.Five == five);
            if (Math.Abs(rise) < SmallestRise && waiting && after != null)
            {
                foreach (var d in _rain.Drops)
                    if (d.Five == five) d.To = after.Value;
                return true;
            }
            bool swap = _settings.SwapLimits && _settings.ShowFiveHour && _shown.Week != null && _shown.Five != null;
            int bowl = swap ? (five ? 0 : 1) : five && _shown.Week != null ? 1 : 0;
            if (rise < SmallestRise || !DropsAllowed || (bowl == 0 ? _picture.Main : _picture.Inner).R == 0)
            {
                _rain.Drops.RemoveAll(d => d.Five == five);
                return false;
            }
            _rain.Add(bowl, five, after!.Value, rise, _picture.Main, _picture.Inner);
            return true;
        }
    }

    public static bool DropsAllowed = true;

    /// <summary>Whether the bubble still has moving waves, liquid or drops, so the island should keep ticking.</summary>
    public bool Active => Px > 0 && _drawn && (_picture.Moves || _liquid.Busy || _rain.Busy);

    /// <summary>Advances the liquid and drops; returns whether the bubble needs a fast (16 ms) frame. The buffer always holds the current picture.</summary>
    public bool Flow(float dt)
    {
        if (Px <= 0 || !_drawn) return false;
        float scale = Px / 100f;
        float x = Px / 2f, y = Px / 2f;
        if (float.IsNaN(_x)) (_x, _y) = (x, y);
        _liquid.Flow((x - _x) / scale, (y - _y) / scale, Px, dt);
        (_x, _y) = (x, y);
        if (_rain.Busy)
        {
            _rain.Step(dt, _liquid, _picture.Main, _picture.Inner, Landed);
            if (Landed.Count > 0)
            {
                foreach (var d in Landed)
                    _shown = d.Five ? _shown with { Five = d.To } : _shown with { Week = d.To };
                Landed.Clear();
                RedrawAll();
                return true;
            }
        }
        if (!_picture.Moves && !_rain.Busy) return false;
        fixed (uint* buf = _buffer) _picture.Pour(buf, _liquid, _rain);
        return _liquid.Busy || _rain.Busy;
    }

    /// <summary>Copies the premultiplied bubble buffer over the island's premultiplied buffer at (ox, oy).</summary>
    public void Composite(uint* dst, int dstW, int dstH, int ox, int oy)
    {
        if (Px <= 0 || !_drawn) return;
        fixed (uint* src = _buffer)
        {
            for (int y = 0; y < Px; y++)
            {
                int dy = oy + y;
                if (dy < 0 || dy >= dstH) continue;
                for (int x = 0; x < Px; x++)
                {
                    int dx = ox + x;
                    if (dx < 0 || dx >= dstW) continue;
                    uint s = src[y * Px + x];
                    if ((s >> 24) == 0) continue;
                    dst[dy * dstW + dx] = Over(s, dst[dy * dstW + dx]);
                }
            }
        }
    }

    /// <summary>Premultiplied source-over: both arguments and the result are ARGB with colour already multiplied by alpha.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static uint Over(uint s, uint d)
    {
        uint inv = 255 - (s >> 24);
        uint a = (s >> 24) + ((d >> 24) * inv + 127) / 255;
        uint r = (s & 0xFF) + (((d & 0xFF) * inv + 127) / 255);
        uint g = ((s >> 8) & 0xFF) + ((((d >> 8) & 0xFF) * inv + 127) / 255);
        uint b = ((s >> 16) & 0xFF) + ((((d >> 16) & 0xFF) * inv + 127) / 255);
        return (Math.Min(a, 255u) << 24) | (Math.Min(r, 255u)) | (Math.Min(g, 255u) << 8) | (Math.Min(b, 255u) << 16);
    }
}
