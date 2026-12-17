namespace UsageBubbles;

/// <summary>How the latest try to read an account went.</summary>
enum ReadState { Loading, Ok, SignedOut, NotInstalled, NoPlan, Failed }

/// <summary>How much of one limit is used. Percent is the provider's own rounded figure; Claude also gives the exact one, in tenths.</summary>
readonly record struct Limit(double Percent, DateTimeOffset? Reset, double? Exact = null)
{
    /// <summary>How full the bubble is, from 0 to 100.</summary>
    public double Level => Percent >= 100 ? 100 : Math.Clamp(Exact is { } e && Math.Abs(e - Percent) <= 1 ? e : Percent, 0, 99.9);

    /// <summary>The number in the circle. It says 100 only when the limit is really used up.</summary>
    public int Shown => Percent >= 100 ? 100 : Math.Clamp((int)Math.Round(Percent), 0, 99);

    /// <summary>Once the reset time has passed the limit is empty again, even before the provider is asked.</summary>
    public Limit At(DateTimeOffset now) => Reset is { } r && r <= now ? new(0, null) : this;
}

/// <summary>What is known about an account at one moment. A limit the plan doesn't have is null.</summary>
sealed record Reading(ReadState State, Limit? Week, Limit? Five, DateTimeOffset ReadAt)
{
    public static readonly Reading Empty = new(ReadState.Loading, null, null, default);

    /// <summary>The monthly limit, which only OpenCode has.</summary>
    public Limit? Month { get; init; }

    /// <summary>The limit in the big circle: the weekly one, unless the month is used up, because that blocks the account for longer.</summary>
    public Limit? Main(DateTimeOffset now) => Month?.At(now) is { Shown: >= 100 } full ? full : Week?.At(now);

    /// <summary>The part that shows. Two readings with the same look need no new drawing.</summary>
    public Look Look(DateTimeOffset now) => new(State, Main(now), Week?.At(now), Five?.At(now));
}

/// <summary>Everything about a reading that shows.</summary>
readonly record struct Look(ReadState State, Limit? Main, Limit? Week, Limit? Five);
