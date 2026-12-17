using static UsageBubbles.Native;

namespace UsageBubbles;

/// <summary>Sample numbers for trying the app without an account (UsageBubbles.exe --demo).</summary>
sealed class DemoSource(Reading r) : Source("")
{
    /// <summary>The reading to show. Tests change it.</summary>
    public Reading Now = r;

    protected override string ActivityFolder => "";
    protected override string SignInFile => "";
    protected override Reading ReadAccount(DateTimeOffset now) => Now;
    public override void Tick(DateTimeOffset now) => Current = Now;
}
