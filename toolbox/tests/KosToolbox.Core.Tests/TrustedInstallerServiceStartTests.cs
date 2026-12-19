using System.Diagnostics;
using System.Text.RegularExpressions;
using KosToolbox.Core.Settings;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// The read-back of a service's startup type after `sc config` as TrustedInstaller (PowerRun then, superUser now) used to parse the text of `sc qc` (START_TYPE, in the language
/// of Windows); it now reads the Start value of the service's registry key, which is what the Service Control Manager keeps.
/// </summary>
public class TrustedInstallerServiceStartTests
{
    static readonly string[] Services = ["Dnscache", "EventLog", "W32Time", "wuauserv", "Spooler", "TrustedInstaller", "BITS", "Winmgmt"];

    static int? ScQc(string service)
    {
        var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "sc.exe"), $"qc {service}") { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true };
        using var p = Process.Start(psi)!;
        var text = p.StandardOutput.ReadToEnd();
        Assert.True(p.WaitForExit(30_000));
        var qc = Regex.Match(text, @"START_TYPE\s*:\s*(\d)");
        return qc.Success ? int.Parse(qc.Groups[1].Value) : null;
    }

    [Fact]
    public void TheStartValueIsWhatScQcReportsOnThisMachine()
    {
        if (!OperatingSystem.IsWindows()) return;
        var compared = 0;
        foreach (var service in Services)
        {
            var start = TrustedInstaller.ServiceStart(service);
            if (start is null) continue; // not installed here
            Assert.Contains(start.Value, new[] { 0, 1, 2, 3, 4 });
            // sc.exe's labels are in the language of Windows: when they can't be read the comparison is skipped for that service
            if (ScQc(service) is not { } viaSc) continue;
            Assert.Equal(viaSc, start.Value);
            compared++;
        }
        Assert.True(compared >= 3, $"only {compared} services could be compared with sc qc");
    }

    [Fact]
    public void AMissingServiceHasNoStartValue()
    {
        if (!OperatingSystem.IsWindows()) return;
        Assert.Null(TrustedInstaller.ServiceStart("no-such-service-kos"));
    }

    [Fact]
    public void TheReadBackNoLongerRunsScQcOrReadsItsText()
    {
        var source = File.ReadAllText(Path.Combine(ImageImportTests.ImageRoot(), "..", "toolbox", "src", "KosToolbox.Core", "Settings", "TrustedInstaller.cs"));
        Assert.DoesNotContain("qc {service}", source);
        Assert.DoesNotContain("Regex", source);
        Assert.Contains("ServiceStart(service) == start", source);
    }
}
