namespace UsageBubbles;

/// <summary>Checks every account on one background thread (UsageBubbles' own sources) and posts to the UI when a reading changes.</summary>
static class Poller
{
    static readonly AutoResetEvent Wake = new(false);
    static volatile TrackerRuntime[] _trackers = [];
    static nint _window;

    public static void Start(nint window)
    {
        _window = window;
        new Thread(Run, 256 * 1024) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "Usage" }.Start();
    }

    public static void SetTrackers(IEnumerable<TrackerRuntime> trackers)
    {
        _trackers = [.. trackers];
        Wake.Set();
    }

    public static void CheckNow() => Wake.Set();

    static void Run()
    {
        TrackerRuntime[] before = [];
        while (true)
        {
            var trackers = _trackers;
            foreach (var removed in before.Except(trackers)) removed.Source.Dispose();
            before = trackers;

            var now = DateTimeOffset.UtcNow;
            foreach (var t in trackers)
            {
                try { t.Source.Tick(now); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException) { }
                var look = t.Source.Current.Look(now);
                if (look == t.LastLook) continue;
                t.LastLook = look;
                Native.PostMessage(_window, PluginApp.UsageChanged, t.Index, 0);
            }
            Wake.WaitOne(Math.Max(1, PluginApp.Settings.UpdateSeconds) * 1000);
        }
    }
}
