using KosToolbox.Core.Bios;
using KosToolbox.Core.Execution;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Tools;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>The elevated write from the request to SCEWIN's command line, in a temp folder. SCEWIN is replaced: nothing here reads or writes a BIOS.</summary>
[Collection("AppPaths.DataRoot")] // AppPaths.TheKosRoot and the Scewin seams are replaced here
public sealed class ScewinApplyTests : IDisposable
{
    readonly string _theKos = AppPaths.TheKosRoot, _dir = Path.Combine(Path.GetTempPath(), "kos-scewin-apply-" + Guid.NewGuid().ToString("N"));
    readonly Action<string> _prepare = Scewin.PrepareFolder;
    readonly Func<string, string?> _signer = Scewin.SignerOf, _owner = Scewin.OwnerProblemOf;
    readonly Func<string, CancellationToken, Task<ProcessResult>> _run = Scewin.RunTool;
    readonly List<string> _ran = new();
    string _vtd = "01";

    public ScewinApplyTests()
    {
        AppPaths.TheKosRoot = Path.Combine(_dir, "TheKOS");
        Scewin.PrepareFolder = d => Directory.CreateDirectory(d);
        Scewin.SignerOf = _ => "American Megatrends International, LLC";
        Scewin.OwnerProblemOf = _ => null;
        Scewin.RunTool = (arguments, _) =>
        {
            _ran.Add(arguments);
            if (arguments.StartsWith("/i")) _vtd = "00";
            else File.WriteAllText(Path.Combine(Scewin.Folder, "SCEWIN", "nvram.txt"), string.Join("\r\n", "HIICrc32= 1A2B3C4D", "", "Setup Question\t= VT-d", "Help String\t= ",
                "Token\t=1\t// Do NOT change this line", "Offset\t=1", "Width\t=01", $"Options\t={(_vtd == "00" ? "*" : "")}[00]Disabled\t// Move \"*\" to the desired Option",
                $"         {(_vtd == "01" ? "*" : "")}[01]Enabled", ""));
            return Task.FromResult(new ProcessResult(0, "", false));
        };
        Directory.CreateDirectory(ToolDiscovery.Root);
        foreach (var f in new[] { "SCEWIN_64.exe", "amifldrv64.sys", "amigendrv64.sys" }) File.WriteAllText(Path.Combine(ToolDiscovery.Root, f), f);
    }

    public void Dispose()
    {
        AppPaths.TheKosRoot = _theKos;
        (Scewin.PrepareFolder, Scewin.SignerOf, Scewin.OwnerProblemOf, Scewin.RunTool) = (_prepare, _signer, _owner, _run);
        try { Directory.Delete(_dir, recursive: true); }
        catch (IOException) { /* a temp folder left behind is harmless */ }
        catch (UnauthorizedAccessException) { /* same */ }
    }

    static Task<BiosResult> Apply(string value, bool confirmed) => Scewin.RunAsync(new BiosJob
    {
        Mode = BiosJob.Apply, RunId = Guid.NewGuid().ToString(), Crc = "1A2B3C4D", IommuOffConfirmed = confirmed, Changes = [new BiosChange { Key = "1/1/01", Value = value }],
    });

    [Theory]
    [InlineData("00", false)] // VT-d off without the confirmation
    [InlineData("7F", true)]  // a value this BIOS doesn't offer
    public async Task ARefusedChangeStopsBeforeScewinWrites_AndLeavesNoBackup(string value, bool confirmed)
    {
        Assert.NotNull((await Apply(value, confirmed)).Error);
        Assert.Equal("/o /s nvram.txt", Assert.Single(_ran)); // only the read
        Assert.Empty(Directory.GetFiles(Scewin.BackupFolder));
    }

    [Fact]
    public async Task TheConfirmedChangeIsWritten()
    {
        var r = await Apply("00", confirmed: true);
        Assert.Null(r.Error);
        Assert.Equal(new[] { "/o /s nvram.txt", "/i /s import.txt", "/o /s nvram.txt" }, _ran);
        Assert.NotNull(r.Backup);
    }
}
