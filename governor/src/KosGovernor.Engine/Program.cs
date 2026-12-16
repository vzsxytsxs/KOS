using KosGovernor.Core;

namespace KosGovernor.Engine;

public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        KosToolbox.Core.Persistence.AdminFolder.UseAdministratorsAsDefaultOwner(); // before anything is written (UAC off: not the launcher's owner)
        return args.Contains("--setup", StringComparer.OrdinalIgnoreCase) ? SetupCommands.Run(args)
        : args.Contains("--firewall-off", StringComparer.OrdinalIgnoreCase) ? EngineHost.FirewallOff()
        : EngineHost.Run();
    }
}
