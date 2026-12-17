using System.Text.Json;

namespace UsageBubbles;

/// <summary>Reads an OpenCode Go plan by asking the OpenCode program. Other ways to use OpenCode have no limits to show.</summary>
sealed class OpenCodeSource(string? account) : Source(account ?? Accounts.Normal(Provider.OpenCode))
{
    protected override string ActivityFolder => Path.Combine(Folder, "opencode");

    // sign-ins are kept in the database, which changes all the time, so its date says nothing; a new sign-in counts as activity instead
    protected override string? SignInFile => null;

    protected override Reading ReadAccount(DateTimeOffset now)
    {
        if (Accounts.Program(Provider.OpenCode) is not { } exe) return new(ReadState.NotInstalled, null, null, now);
        Reading? result = null;
        try
        {
            // "standalone" answers this one question and leaves the OpenCode that may be running alone
            Talk(exe, ["api", "--standalone", "GET", "/api/experimental/usage/limits"], i => Accounts.Prepare(i, Provider.OpenCode, account), "",
                (line, _) =>
                {
                    result = Parse(line, now);
                    return true;
                });
        }
        finally { ForgetChanges(); } // asking writes to OpenCode's log, which is not the account being used
        return result!;
    }

    /// <summary>Takes the limits out of OpenCode's answer. It is empty when no OpenCode account is signed in.</summary>
    internal static Reading Parse(JsonElement answer, DateTimeOffset now)
    {
        if (!answer.TryGetProperty("data", out var data)) return new(ReadState.Failed, null, null, now);
        if (data.ValueKind == JsonValueKind.Null) return new(ReadState.SignedOut, null, null, now);
        if (!data.TryGetProperty("go", out var go) || go.ValueKind != JsonValueKind.Object) return new(ReadState.NoPlan, null, null, now);
        return new(ReadState.Ok, Window(go, "weekly"), Window(go, "rolling"), now) { Month = Window(go, "monthly") };
    }

    static Limit Window(JsonElement go, string name)
    {
        var w = go.GetProperty(name);
        return new(w.GetProperty("limited").GetBoolean() ? 100 : w.GetProperty("percent").GetDouble(),
            DateTimeOffset.FromUnixTimeMilliseconds((long)w.GetProperty("resetsAt").GetDouble()));
    }
}
