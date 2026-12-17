using System.Runtime.InteropServices;
using static UsageBubbles.Native;

namespace UsageBubbles;

readonly record struct ScreenRect(int L, int T, int R, int B)
{
    public int Width => R - L;
    public int Height => B - T;
    public bool Overlaps(ScreenRect o) => L < o.R && R > o.L && T < o.B && B > o.T;
}

/// <summary>A visible island of rustyfiles' Dock: its window and its glass rectangle in physical screen pixels.</summary>
sealed record DockIsland(nint Hwnd, ScreenRect Glass, string Device);

/// <summary>Everything the plugin needs to know about one monitor's Dock.</summary>
sealed record DockMonitor(MonitorInfo2 Monitor, DockIsland Right, IReadOnlyList<ScreenRect> Others);

/// <summary>
/// Finds rustyfiles' Dock without asking rustyfiles to change: its islands are visible, layered, no-activate, tool-style GPUI
/// windows ("Zed::Window") owned by a running `rustyfiles.exe`. Their glass is the client area inset by the Dock's own edge margin
/// (`EDGE_MARGIN * dock unit`), which gives the exact visible rectangle on every DPI.
/// </summary>
static unsafe class DockScanner
{
    static List<MonitorInfo2>? _monitors;
    static List<IslandCandidate>? _candidates;

    sealed record IslandCandidate(nint Hwnd, ScreenRect Glass, string Device);

    [UnmanagedCallersOnly]
    static int MonitorProc(nint hmon, nint hdc, RECT* rect, nint lparam)
    {
        var mi = new MONITORINFOEX { Size = (uint)sizeof(MONITORINFOEX) };
        if (GetMonitorInfoEx(hmon, &mi) != 0 && _monitors != null)
        {
            uint dx = 96, dy = 96;
            if (GetDpiForMonitor(hmon, 0, &dx, &dy) != 0 || dx == 0) dx = 96;
            string device = new string(mi.Device);
            int zero = device.IndexOf('\0');
            if (zero >= 0) device = device[..zero];
            _monitors.Add(new MonitorInfo2(device,
                mi.Monitor.L, mi.Monitor.T, mi.Monitor.R, mi.Monitor.B,
                mi.Work.L, mi.Work.T, mi.Work.R, mi.Work.B,
                dx / 96f, (mi.Flags & 1) != 0));
        }
        return 1;
    }

    /// <summary>All displays now, in physical pixels, each with its own DPI scale.</summary>
    public static List<MonitorInfo2> Monitors()
    {
        var list = new List<MonitorInfo2>();
        _monitors = list;
        try
        {
            EnumDisplayMonitors(0, null, &MonitorProc, 0);
        }
        finally { _monitors = null; }
        return list;
    }

    [UnmanagedCallersOnly]
    static int WindowProc(nint hwnd, nint lparam)
    {
        if (_candidates == null) return 1;
        if (IsWindowVisible(hwnd) == 0) return 1;
        nint ex = GetWindowLongPtr(hwnd, GWL_EXSTYLE);
        long need = (long)(WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE);
        if (((long)ex & need) != need) return 1;

        char* cls = stackalloc char[64];
        int n = GetClassName(hwnd, cls, 64);
        if (n <= 0 || new string(cls, 0, n) != "Zed::Window") return 1;

        uint pid = 0;
        GetWindowThreadProcessId(hwnd, &pid);
        if (pid == 0) return 1;
        string exe = ProcessPath(pid);
        if (!Path.GetFileName(exe).Equals("rustyfiles.exe", StringComparison.OrdinalIgnoreCase)) return 1;

        var cr = new RECT();
        if (GetClientRect(hwnd, &cr) == 0) return 1;
        int cw = cr.R - cr.L, ch = cr.B - cr.T;
        if (cw < 20 || ch < 12) return 1;

        var origin = new POINT { X = 0, Y = 0 };
        if (ClientToScreen(hwnd, &origin) == 0) return 1;

        nint mon = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
        string device = "";
        var mi = new MONITORINFOEX { Size = (uint)sizeof(MONITORINFOEX) };
        if (GetMonitorInfoEx(mon, &mi) != 0)
        {
            device = new string(mi.Device);
            int z = device.IndexOf('\0');
            if (z >= 0) device = device[..z];
        }

        // The client area holds the glass plus EDGE_MARGIN (4 design units) of transparent margin on every side. The dock unit is
        // the monitor's DPI times the dock size; the plugin reads the monitor DPI again in Scan so this is finished there.
        _candidates.Add(new IslandCandidate(hwnd, new ScreenRect(origin.X, origin.Y, origin.X + cw, origin.Y + ch), device));
        return 1;
    }

    static string ProcessPath(uint pid)
    {
        nint h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, 0, pid);
        if (h == 0) return "";
        try
        {
            char* buf = stackalloc char[1024];
            uint len = 1024;
            if (QueryFullProcessImageName(h, 0, buf, &len) == 0 || len == 0) return "";
            return new string(buf, 0, (int)len);
        }
        finally { CloseHandle(h); }
    }

    /// <summary>
    /// The monitors whose Dock right island is visible now. `settings` and `look` give the DPI unit and side height that pick the
    /// right island among the three (the tallest is the middle one; the right one is the rightmost of the side-height islands).
    /// </summary>
    public static List<DockMonitor> ScanDock(RustySettings settings, RustyLook look, List<MonitorInfo2> monitors)
    {
        var raw = new List<IslandCandidate>();
        _candidates = raw;
        try
        {
            EnumWindows(&WindowProc, 0);
        }
        finally { _candidates = null; }

        // Turn every client rectangle into its glass rectangle using that monitor's dock unit.
        var all = new List<IslandCandidate>();
        foreach (var c in raw)
        {
            var mon = monitors.FirstOrDefault(m => m.Device == c.Device);
            if (mon == null) continue;
            int inset = (int)MathF.Round(4f * look.UnitPx(mon.DpiScale), MidpointRounding.AwayFromZero);
            int cw = c.Glass.Width, ch = c.Glass.Height;
            var glass = new ScreenRect(c.Glass.L + inset, c.Glass.T + inset, c.Glass.R - inset, c.Glass.B - inset);
            if (glass.Width > 0 && glass.Height > 0) all.Add(new IslandCandidate(c.Hwnd, glass, c.Device));
        }

        var result = new List<DockMonitor>();
        foreach (var mon in monitors)
        {
            var here = all.Where(c => c.Device == mon.Device).ToList();
            if (here.Count == 0) continue;

            int sideH = look.SideHeightPx(mon.DpiScale);
            int tolerance = Math.Max(2, (int)MathF.Round(sideH * 0.12f));
            // A bottom dock: the right island is the rightmost side-height island. If "side islands as tall as the middle" is on,
            // every island is that tall, and the rightmost one is still the right island. A right-edge dock stacks its three islands
            // in one column at the right edge, and the right island is the bottom one: the same ordering picks it too.
            var eligible = here.Where(c => Math.Abs(c.Glass.Height - sideH) <= tolerance).ToList();
            if (eligible.Count == 0) eligible = here;
            var right = eligible.OrderByDescending(c => c.Glass.R).ThenByDescending(c => c.Glass.B).First();
            var others = here.Where(c => c.Hwnd != right.Hwnd).Select(c => c.Glass).ToList();
            result.Add(new DockMonitor(mon, new DockIsland(right.Hwnd, right.Glass, right.Device), others));
        }
        return result;
    }

    /// <summary>
    /// Where the plugin island stands: its own glass at the right island's height, immediately to its left with the Dock's least gap,
    /// never covering another island. Pure and tested. `None`: no room on this monitor.
    /// </summary>
    public static ScreenRect? PlaceIsland(DockMonitor dock, int widthPx, int gapPx)
    {
        var mon = dock.Monitor;
        var right = dock.Right.Glass;
        int h = right.Height;
        if (widthPx <= 0 || h <= 0) return null;
        var want = new ScreenRect(right.L - gapPx - widthPx, right.B - h, right.L - gapPx, right.B);
        if (want.L >= mon.Left && !dock.Others.Any(o => want.Overlaps(o))) return want;

        // No room right beside the right island (a wide middle island, a narrow screen): stand to the left of the island that would be
        // covered, still on the same bottom line and never on top of anything. The Dock leaves the gap it asks for.
        var blockers = dock.Others.Where(o => want.Overlaps(o)).ToList();
        if (blockers.Count > 0)
        {
            int x = blockers.Min(o => o.L) - gapPx - widthPx;
            var beside = new ScreenRect(x, right.B - h, x + widthPx, right.B);
            if (beside.L >= mon.Left && !dock.Others.Any(o => beside.Overlaps(o))) return beside;
        }
        return null;
    }
}
