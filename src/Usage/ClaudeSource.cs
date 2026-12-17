using System.Globalization;
using System.Text.Json;
using static UsageBubbles.Native;

namespace UsageBubbles;

/// <summary>Reads a Claude account by asking Claude Code for its usage.</summary>
sealed class ClaudeSource(string? account) : Source(account ?? Accounts.Normal(Provider.Claude))
{
    protected override string ActivityFolder => Path.Combine(Folder, "projects");
    protected override string SignInFile => Path.Combine(Folder, ".credentials.json");

    protected override Reading ReadAccount(DateTimeOffset now)
    {
        if (Accounts.Program(Provider.Claude) is not { } exe) return new(ReadState.NotInstalled, null, null, now);
        Reading? result = null;
        // asks for plan usage only; no message is sent to Claude, so this uses none of the limit
        Talk(exe, ["-p", "--input-format", "stream-json", "--output-format", "stream-json", "--verbose", "--no-session-persistence",
                   "--setting-sources", "", "--strict-mcp-config", "--tools", ""],
            i => Accounts.Prepare(i, Provider.Claude, account),
            """{"type":"control_request","request_id":"usage","request":{"subtype":"get_usage","skip_behaviors":true}}""",
            (line, _) =>
            {
                if (line.GetProperty("type").GetString() != "control_response") return false;
                var outer = line.GetProperty("response");
                result = outer.GetProperty("subtype").GetString() == "success"
                    ? Parse(outer.GetProperty("response"), now)
                    : new(ReadState.Failed, null, null, now);
                return true;
            });
        return result!;
    }

    /// <summary>Takes the limits out of Claude Code's answer.</summary>
    internal static Reading Parse(JsonElement r, DateTimeOffset now)
    {
        if (!r.TryGetProperty("rate_limits", out var limits) || limits.ValueKind != JsonValueKind.Object)
        {
            bool signedOut = r.TryGetProperty("subscription_type", out var plan) && plan.ValueKind == JsonValueKind.Null;
            return new(signedOut ? ReadState.SignedOut : ReadState.Failed, null, null, now);
        }
        Limit? week = Window(limits, "seven_day"), five = Window(limits, "five_hour");
        return new(week == null && five == null ? ReadState.Failed : ReadState.Ok, week, five, now);
    }

    static Limit? Window(JsonElement limits, string name)
    {
        if (!limits.TryGetProperty(name, out var w) || w.ValueKind != JsonValueKind.Object) return null;
        if (!w.TryGetProperty("utilization", out var u) || u.ValueKind != JsonValueKind.Number) return null;
        DateTimeOffset? reset = w.TryGetProperty("resets_at", out var at) && at.ValueKind == JsonValueKind.String
            && DateTimeOffset.TryParse(at.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var d) ? d : null;
        double? exact = w.TryGetProperty("utilization_precise", out var e) && e.ValueKind == JsonValueKind.Number
            ? e.GetDouble() : null;
        return new(u.GetDouble(), reset, exact);
    }
}
