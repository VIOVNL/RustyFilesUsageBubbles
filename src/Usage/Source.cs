using System.Diagnostics;
using System.Text.Json;
using System.Text;
using static UsageBubbles.Native;

namespace UsageBubbles;

/// <summary>Reads one account. Passwords and tokens are never opened: the official Claude Code, Codex and OpenCode programs do the asking.</summary>
abstract class Source(string folder) : IDisposable
{
    /// <summary>The shortest time between two full reads: while the account is in use, when it is idle, and after repeated failures.</summary>
    static readonly TimeSpan ActiveGap = TimeSpan.FromSeconds(60), IdleGap = TimeSpan.FromMinutes(5), MaxBackoff = TimeSpan.FromMinutes(15);

    const int AnswerWithin = 20_000; // milliseconds

    protected readonly string Folder = folder;

    /// <summary>The newest reading.</summary>
    public volatile Reading Current = Reading.Empty;

    /// <summary>Set to ask for a full read at the next check.</summary>
    public volatile bool ReadNow;

    DateTimeOffset _lastFull, _nextFull;
    DateTime _signInStamp;
    int _failures;
    bool _active;
    nint _watch = -1;

    /// <summary>A folder in which files change while the account is being used on this PC.</summary>
    protected abstract string ActivityFolder { get; }

    /// <summary>The file that exists when the account is signed in. It is never opened. Null when the provider has no such file.</summary>
    protected abstract string? SignInFile { get; }

    /// <summary>Asks the provider's program for the usage. This can take seconds.</summary>
    protected abstract Reading ReadAccount(DateTimeOffset now);

    /// <summary>Looks for usage that is already on this PC.</summary>
    protected virtual void ReadLocal(bool activity) { }

    /// <summary>The cheap check. Starts a full account read only when something suggests the numbers have moved.</summary>
    public virtual void Tick(DateTimeOffset now)
    {
        bool activity = Changed();
        _active |= activity;
        ReadLocal(activity);

        var c = Current;
        bool reset = WasReset(c.Month) || WasReset(c.Week) || WasReset(c.Five);
        bool signInChanged = Stamp() != _signInStamp;
        // without a sign-in file, activity is the only hint that someone has signed in
        bool worthAsking = c.State == ReadState.Ok || SignInFile == null && c.State is ReadState.SignedOut or ReadState.NoPlan;
        bool moved = (reset || _active) && worthAsking && now - _lastFull >= ActiveGap;
        bool due = ReadNow || signInChanged || now >= _nextFull || moved;
        if (!due) return;

        ReadNow = false;
        _active = false;
        _lastFull = now;
        Reading r;
        try { r = ReadAccount(now); }
        catch (Exception e) when (IsUnreadable(e) || e is System.ComponentModel.Win32Exception or TimeoutException)
        {
            r = new(ReadState.Failed, null, null, now);
        }

        if (r.State == ReadState.Failed)
        {
            // keep showing the last good numbers and wait longer after each failure
            _nextFull = now + TimeSpan.FromTicks(Math.Min(MaxBackoff.Ticks, ActiveGap.Ticks << Math.Min(_failures++, 4)));
            r = Current with { State = ReadState.Failed };
        }
        else
        {
            _failures = 0;
            _nextFull = now + (r.State == ReadState.Ok ? IdleGap : MaxBackoff);
        }
        Current = r;
        _signInStamp = Stamp();

        bool WasReset(Limit? limit) => limit?.Reset is { } at && at <= now && at > _lastFull;
    }

    /// <summary>Whether an error means that a file or answer is missing, locked or damaged, such as a date that cannot exist.</summary>
    protected static bool IsUnreadable(Exception e) => e is IOException or UnauthorizedAccessException or JsonException
        or InvalidOperationException or KeyNotFoundException or FormatException or OverflowException or ArgumentOutOfRangeException;

    /// <summary>Only the file's date is looked at, so a new sign-in is noticed without reading it.</summary>
    DateTime Stamp() => SignInFile is { } file ? File.GetLastWriteTimeUtc(file) : default;

    protected bool HasSignIn => File.Exists(SignInFile);

    /// <summary>Windows flags the folder when anything inside it changes, so an idle account costs almost nothing.</summary>
    bool Changed()
    {
        if (_watch == -1)
        {
            if (!Directory.Exists(ActivityFolder)) return false;
            _watch = Native.FindFirstChangeNotification(ActivityFolder, 1,
                Native.FILE_NOTIFY_CHANGE_FILE_NAME | Native.FILE_NOTIFY_CHANGE_SIZE | Native.FILE_NOTIFY_CHANGE_LAST_WRITE);
            return false;
        }
        if (Native.WaitForSingleObject(_watch, 0) != Native.WAIT_OBJECT_0) return false;
        Native.FindNextChangeNotification(_watch);
        return true;
    }

    /// <summary>Ignores what has changed in the folder until now. Windows can have several changes waiting.</summary>
    protected void ForgetChanges()
    {
        for (int i = 0; i < 20 && Changed(); i++) { }
    }

    /// <summary>Stops watching the folder.</summary>
    public void Dispose()
    {
        if (_watch != -1) Native.FindCloseChangeNotification(_watch);
        _watch = -1;
    }

    /// <summary>Runs a program hidden, sends it a line and hands back each JSON line until the handler has what it needs.</summary>
    protected static void Talk(string exe, string[] args, Action<ProcessStartInfo> setup, string first,
        Func<JsonElement, StreamWriter, bool> onLine)
    {
        Directory.CreateDirectory(Settings.Home);
        var info = new ProcessStartInfo(exe)
        {
            UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Settings.Home,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false), StandardOutputEncoding = Encoding.UTF8
        };
        foreach (var a in args) info.ArgumentList.Add(a);
        setup(info);
        using var p = Process.Start(info)!;
        bool expired = false, done = false;
        using var limit = new Timer(_ =>
        {
            expired = true;
            Stop(p);
        }, null, AnswerWithin, Timeout.Infinite);
        try
        {
            p.ErrorDataReceived += static (_, _) => { }; // drained so the program can't block on it
            p.BeginErrorReadLine();
            p.StandardInput.WriteLine(first);
            p.StandardInput.Flush();
            while (!done && p.StandardOutput.ReadLine() is { } line)
            {
                if (line.Length == 0 || line[0] != '{') continue;
                using var doc = JsonDocument.Parse(line);
                done = onLine(doc.RootElement, p.StandardInput);
            }
            p.StandardInput.Close();
            p.WaitForExit(2000);
        }
        finally { Stop(p); }
        if (!done) throw expired ? new TimeoutException() : new IOException("No answer");
    }

    static void Stop(Process p)
    {
        try
        {
            if (!p.HasExited) p.Kill(true);
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or AggregateException) { }
    }

    /// <summary>Makes the source that fits a tracker.</summary>
    public static Source For(TrackerConfig t) => t.Provider switch
    {
        Provider.Claude => new ClaudeSource(t.Folder),
        Provider.Codex => new CodexSource(t.Folder),
        _ => new OpenCodeSource(t.Folder)
    };
}
