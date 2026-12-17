namespace UsageBubbles;

static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        if (args.Contains("--self-test")) return SelfTest.Run();
        if (args.Contains("--install-startup"))
        {
            Startup.Set(true);
            return 0;
        }
        if (args.Contains("--uninstall-startup"))
        {
            Startup.Set(false);
            return 0;
        }
        return PluginApp.Run(args);
    }
}
