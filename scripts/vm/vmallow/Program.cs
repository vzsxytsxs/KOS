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

const string Name = "KOS test: VM agent server inbound";
WfpFilter Permit() => new(Name, Wfp.LayerAcceptV4, WfpAction.Permit, FirewallPolicy.WeightAllow,
    [WfpCondition.App(python), WfpCondition.Protocol(6), WfpCondition.LocalPort(8765), WfpCondition.RemoteNetwork(IPAddress.Parse("192.168.235.0"), 24)]);

using var s = WfpSession.Open(dynamic: true);
var id = s.Add(Permit());
Console.WriteLine($"permit added (filter {id}) for {python}; Ctrl+C or kill to remove");
// The permit sits in KOS Firewall's provider and sublayer, so every rebuild of KOS Firewall's filters (a config change, a network change
// such as a VM rebooting on VMnet8) deletes it. A test run saw exactly that: the guest lost the server after a reboot. Put it back when it is gone.
var end = DateTime.UtcNow.AddHours(3);
while (DateTime.UtcNow < end)
{
    Thread.Sleep(TimeSpan.FromSeconds(2));
    try
    {
        if (s.Filters().Any(f => f.Name == Name)) continue;
        // KOS Firewall's provider gone = KOS Firewall is off and Windows Firewall applies: no permit is needed, and recreating the provider
        // here (as a dynamic object) would make KOS Firewall's next TurnOn fail. A rebuild never deletes the provider.
        if (!s.ProviderExists()) continue;
        id = s.Add(Permit());
        Console.WriteLine($"{DateTime.Now:T} permit was removed (KOS Firewall rebuilt its filters): added again (filter {id})");
    }
    catch (Exception ex) { Console.Error.WriteLine($"{DateTime.Now:T} could not check or add the permit: {ex.Message}"); }
}
return 0;
