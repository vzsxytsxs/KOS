using KosToolbox.Core.Tools;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// CPU-Z's report is written next to its exe, in the tools folder, which only administrators can write: a Toolbox that isn't elevated can't delete it, so an old one may
/// still be there at the next run. Only a report written after this run started counts.
/// </summary>
public class CpuzReportTests : IDisposable
{
    readonly string _file = Path.Combine(Path.GetTempPath(), "kos-cpuz-report-test-" + Guid.NewGuid().ToString("N") + ".txt");

    public void Dispose() { try { File.Delete(_file); } catch (IOException) { /* a temp file that is still open is left to the OS */ } }

    [Fact]
    public void AReportWrittenAfterTheRunStartedIsFresh()
    {
        var started = DateTime.UtcNow;
        File.WriteAllText(_file, "report");
        Assert.True(Cpuz.ReportIsFresh(_file, started));
    }

    [Fact]
    public void AnOldLeftoverIsNotRead()
    {
        File.WriteAllText(_file, "old report");
        File.SetLastWriteTimeUtc(_file, DateTime.UtcNow.AddHours(-3));
        Assert.False(Cpuz.ReportIsFresh(_file, DateTime.UtcNow));
    }
}
