namespace UsageBubbles;

/// <summary>Where a tracker's circle sits in its buffer.</summary>
/// <param name="W">The width of the buffer in pixels.</param>
/// <param name="H">The height of the buffer in pixels.</param>
/// <param name="Left">The left edge of the circle in pixels.</param>
/// <param name="Top">The top edge of the circle in pixels.</param>
/// <param name="Px">The diameter in pixels.</param>
/// <param name="Dip">The diameter at 100% scaling, which decides how much detail fits.</param>
/// <param name="Slice">Which part of a group's background to draw.</param>
readonly record struct View(int W, int H, int Left, int Top, int Px, int Dip, Slice Slice);

/// <summary>Which part of a group's shared background a tracker draws.</summary>
enum Slice { Alone, First, Middle, Last }

/// <summary>What a tracker's circle shows.</summary>
readonly record struct Scene(Provider Provider, Reading Reading, string Name, Settings Settings, bool Dark, DateTimeOffset Now);
