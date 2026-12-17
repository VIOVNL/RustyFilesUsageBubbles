using System.Text.Json;
using static UsageBubbles.Native;

namespace UsageBubbles;

/// <summary>Reads a Codex account by asking the Codex program, and between those reads from the session files Codex writes.</summary>
sealed class CodexSource(string? account) : Source(account ?? Accounts.Normal(Provider.Codex))
{
    /// <summary>At most this much of a session file is read at once, in bytes.</summary>
    const int MaxRead = 1 << 20;

    string? _file; // the session file in use, and how much of it has been read
    long _length;

    protected override string ActivityFolder => Path.Combine(Folder, "sessions");
    protected override string SignInFile => Path.Combine(Folder, "auth.json");

    protected override Reading ReadAccount(DateTimeOffset now)
    {
        if (!HasSignIn) return new(ReadState.SignedOut, null, null, now);
        if (Accounts.Program(Provider.Codex) is not { } exe) return new(ReadState.NotInstalled, null, null, now);
        Reading? result = null;
        Talk(exe, ["app-server"], i => Accounts.Prepare(i, Provider.Codex, account),
            """{"id":1,"method":"initialize","params":{"clientInfo":{"name":"usage-bubbles","version":"1.0"}}}""",
            (line, send) =>
            {
                // anything without a number, or with a method, is not an answer
                if (!line.TryGetProperty("id", out var id) || id.ValueKind != JsonValueKind.Number) return false;
                if (line.TryGetProperty("method", out _)) return false;
                if (id.GetInt32() == 1)
                {
                    send.WriteLine("""{"method":"initialized"}""");
                    send.WriteLine("""{"id":2,"method":"account/rateLimits/read","params":null}""");
                    send.Flush();
                    return false;
                }
                result = line.TryGetProperty("result", out var ok)
                    ? Parse(ok.GetProperty("rateLimits"), "usedPercent", "windowDurationMins", "resetsAt", now)
                    : new(ReadState.Failed, null, null, now);
                return true;
            });
        return result!;
    }

    /// <summary>
    /// Codex writes its limits into the session file after each answer, so usage on this PC shows up
    /// without asking the server.
    /// </summary>
    protected override void ReadLocal(bool activity)
    {
        try
        {
            if (activity || _file == null && Directory.Exists(ActivityFolder))
            {
                var newest = new DirectoryInfo(ActivityFolder).EnumerateFiles("rollout-*.jsonl", SearchOption.AllDirectories)
                    .MaxBy(f => f.LastWriteTimeUtc);
                if (newest != null && newest.FullName != _file)
                {
                    _length = _file == null ? newest.Length : 0;
                    _file = newest.FullName;
                }
            }
            if (_file == null) return;
            using var f = new FileStream(_file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1);
            if (f.Length == _length) return;
            long from = Math.Max(f.Length < _length ? 0 : _length, f.Length - MaxRead);
            var buffer = new byte[f.Length - from];
            f.Position = from;
            int n = f.ReadAtLeast(buffer, buffer.Length, false);
            int end = buffer.AsSpan(0, n).LastIndexOf((byte)'\n');
            if (end < 0) return; // the line is still being written
            _length = from + end + 1;
            if (LastLimits(buffer.AsSpan(0, end)) is { } r && r.ReadAt > Current.ReadAt) Current = r;
        }
        catch (Exception e) when (IsUnreadable(e)) { }
    }

    /// <summary>Finds the newest limits in a piece of a session file.</summary>
    internal static Reading? LastLimits(ReadOnlySpan<byte> text)
    {
        while (text.LastIndexOf("\"rate_limits\":{"u8) is var at and >= 0)
        {
            int start = text[..at].LastIndexOf((byte)'\n') + 1, stop = text[at..].IndexOf((byte)'\n');
            var line = text[start..(stop < 0 ? text.Length : at + stop)];
            text = text[..start];
            JsonDocument doc;
            try
            {
                var reader = new Utf8JsonReader(line);
                doc = JsonDocument.ParseValue(ref reader);
            }
            catch (JsonException) { continue; } // the first line can be cut off
            using (doc)
            {
                var root = doc.RootElement;
                if (!root.TryGetProperty("payload", out var payload) || !payload.TryGetProperty("rate_limits", out var limits)) continue;
                // some models have their own separate limit; the tracker shows the plan's main one
                if (limits.TryGetProperty("limit_id", out var id) && id.ValueKind == JsonValueKind.String && id.GetString() != "codex") continue;
                var r = Parse(limits, "used_percent", "window_minutes", "resets_at",
                    root.GetProperty("timestamp").GetDateTimeOffset());
                if (r.State == ReadState.Ok) return r;
            }
        }
        return null;
    }

    /// <summary>Plans differ in which limits they have and in what order, so each one is recognised by its length.</summary>
    internal static Reading Parse(JsonElement limits, string used, string minutes, string resets, DateTimeOffset now)
    {
        Limit? week = null, five = null;
        foreach (var name in (ReadOnlySpan<string>)["primary", "secondary"])
        {
            if (!limits.TryGetProperty(name, out var w) || w.ValueKind != JsonValueKind.Object) continue;
            DateTimeOffset? reset = w.TryGetProperty(resets, out var at) && at.ValueKind == JsonValueKind.Number
                ? DateTimeOffset.FromUnixTimeSeconds(at.GetInt64()) : null;
            var limit = new Limit(w.GetProperty(used).GetDouble(), reset);
            bool isShort = w.TryGetProperty(minutes, out var m) && m.ValueKind == JsonValueKind.Number && m.GetInt64() < 24 * 60;
            if (isShort) five = limit;
            else week = limit;
        }
        return new(week == null && five == null ? ReadState.Failed : ReadState.Ok, week, five, now);
    }
}
