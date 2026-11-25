// Lets the test VM (VMnet8, 192.168.235.0/24) reach the host's VM agent server (python.exe, TCP 8765) through KOS Firewall:
// one permit in KOS Firewall's sublayer, in a dynamic session, so it vanishes when this process exits (3 h at most).
// Needs an elevated shell. The python path is the first argument, KOSVM_PYTHON, or the newest per-user Python 3 install.
using System.Net;
using KosToolbox.Core.Firewall;

string? python = args.Length > 0 ? args[0] : Environment.GetEnvironmentVariable("KOSVM_PYTHON");
if (string.IsNullOrEmpty(python))
{
    var root = Path.Combine(Environment.GetEnvironmentVariable("LOCALAPPDATA") ?? "", "Programs", "Python");
    python = Directory.Exists(root)
        ? Directory.GetDirectories(root, "Python3*").OrderDescending().Select(d => Path.Combine(d, "python.exe")).FirstOrDefault(File.Exists)
        : null;
}
if (python is null || !File.Exists(python)) { Console.Error.WriteLine("python.exe not found: pass its path or set KOSVM_PYTHON."); return 2; }

using var s = WfpSession.Open(dynamic: true);
var id = s.Add(new WfpFilter("KOS test: VM agent server inbound", Wfp.LayerAcceptV4, WfpAction.Permit, FirewallPolicy.WeightAllow,
    [WfpCondition.App(python), WfpCondition.Protocol(6), WfpCondition.LocalPort(8765), WfpCondition.RemoteNetwork(IPAddress.Parse("192.168.235.0"), 24)]));
Console.WriteLine($"permit added (filter {id}) for {python}; Ctrl+C or kill to remove");
Thread.Sleep(TimeSpan.FromHours(3));
return 0;
