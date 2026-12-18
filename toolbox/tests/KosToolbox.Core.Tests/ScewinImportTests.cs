using KosToolbox.Core.Bios;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Tools;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// BIOS › Choose the file (Phase 21 item 6): SCEWIN has no public download, so the user points at the SCEWIN_64.exe they have. What the elevated side
/// accepts as a request, and that a copy only lands in tools\SCEWIN when every file carries AMI's signature and passes the owner check there.
/// The admin-only folders, the signer and the owner are seams (they need administrator rights and real AMI files).
/// </summary>
[Collection("AppPaths.DataRoot")] // AppPaths.TheKosRoot and the Scewin seams are replaced here
public sealed class ScewinImportTests : IDisposable
{
    readonly string _theKos = AppPaths.TheKosRoot;
    readonly Action<string> _prepare = Scewin.PrepareFolder;
    readonly Func<string, string?> _signer = Scewin.SignerOf, _owner = Scewin.OwnerProblemOf;
    readonly string _dir = Path.Combine(Path.GetTempPath(), "kos-scewin-test-" + Guid.NewGuid().ToString("N"));
    readonly string _picked;

    public ScewinImportTests()
    {
        AppPaths.TheKosRoot = Path.Combine(_dir, "TheKOS");
        Scewin.PrepareFolder = d => Directory.CreateDirectory(d);
        Scewin.SignerOf = _ => "American Megatrends International, LLC";
        Scewin.OwnerProblemOf = _ => null;
        var from = Path.Combine(_dir, "Downloads", "Board tools");
        Directory.CreateDirectory(from);
        foreach (var f in new[] { "SCEWIN_64.exe", "amifldrv64.sys", "amigendrv64.sys" }) File.WriteAllText(Path.Combine(from, f), f);
        _picked = Path.Combine(from, "SCEWIN_64.exe");
    }

    public void Dispose()
    {
        AppPaths.TheKosRoot = _theKos;
        Scewin.PrepareFolder = _prepare;
        Scewin.SignerOf = _signer;
        Scewin.OwnerProblemOf = _owner;
        try { Directory.Delete(_dir, recursive: true); }
        catch (IOException) { /* a temp folder left behind is harmless */ }
        catch (UnauthorizedAccessException) { /* same */ }
    }

    static BiosJob Job(string mode, string? source) => new() { Mode = mode, RunId = Guid.NewGuid().ToString(), Source = source };

    [Fact]
    public void TheElevatedSideTakesOnlyAFullPathToScewin_AndOnlyForAnImport()
    {
        Scewin.Validate(Job(BiosJob.Import, @"C:\Board tools\SCEWIN_64.exe"));
        Scewin.Validate(Job(BiosJob.Import, @"C:\Board tools\scewin_64.EXE"));
        foreach (var bad in new string?[] { null, "SCEWIN_64.exe", @"Board\SCEWIN_64.exe", @"C:\Board tools\evil.exe", @"C:\Board tools\SCEWIN_64.exe.lnk", @"\\?\C:\x\other.exe",
                     @"\\?\C:\x\SCEWIN_64.exe", @"\\server\share\SCEWIN_64.exe", @"\\.\C:\x\SCEWIN_64.exe", @"C:\\server\SCEWIN_64.exe" })
            Assert.Throws<InvalidOperationException>(() => Scewin.Validate(Job(BiosJob.Import, bad)));
        Assert.Throws<InvalidOperationException>(() => Scewin.Validate(Job(BiosJob.Read, @"C:\Board tools\SCEWIN_64.exe"))); // a read never takes a file
        var withChanges = Job(BiosJob.Import, @"C:\Board tools\SCEWIN_64.exe");
        withChanges.Changes.Add(new BiosChange { Key = "1/2/3", Value = "1" });
        Assert.Throws<InvalidOperationException>(() => Scewin.Validate(withChanges));
    }

    [Fact]
    public void ASignedScewinAndItsDriversAreCopiedIntoTheToolsFolder_WhereTheBiosPageFindsIt()
    {
        Assert.Null(Scewin.Find());
        Scewin.Import(_picked);
        Assert.Equal(Path.Combine(ToolDiscovery.Root, "SCEWIN", "SCEWIN_64.exe"), Scewin.Find());
        foreach (var f in new[] { "SCEWIN_64.exe", "amifldrv64.sys", "amigendrv64.sys" })
            Assert.Equal(f, File.ReadAllText(Path.Combine(ToolDiscovery.Root, "SCEWIN", f)));
        Assert.Single(Directory.GetDirectories(ToolDiscovery.Root)); // no stage folder left
    }

    [Fact]
    public void AFileNotSignedByAmiIsRefused_AndNothingIsLeftInTheToolsFolder()
    {
        // The signer is read on the COPY: one driver signed by someone else stops the whole import.
        Scewin.SignerOf = p => p.EndsWith("amigendrv64.sys", StringComparison.OrdinalIgnoreCase) ? "Someone Else" : "American Megatrends International, LLC";
        var ex = Assert.Throws<InvalidOperationException>(() => Scewin.Import(_picked));
        Assert.Contains("amigendrv64.sys", ex.Message);
        Assert.Null(Scewin.Find());
        Assert.Empty(Directory.GetDirectories(ToolDiscovery.Root));
        Scewin.SignerOf = _ => null; // unsigned
        Assert.Throws<InvalidOperationException>(() => Scewin.Import(_picked));
        Assert.Empty(Directory.GetDirectories(ToolDiscovery.Root));
    }

    [Fact]
    public void ACopyWhoseOwnerFailsTheCheckIsRefusedAndRemoved()
    {
        Scewin.OwnerProblemOf = p => p.EndsWith("SCEWIN_64.exe", StringComparison.OrdinalIgnoreCase) ? "owned by a standard user" : null;
        var ex = Assert.Throws<InvalidOperationException>(() => Scewin.Import(_picked));
        Assert.Equal("owned by a standard user", ex.Message);
        Assert.False(Directory.Exists(Scewin.ImportFolder));
        Assert.Null(Scewin.Find());
    }

    [Fact]
    public void AMissingDriverIsRefusedBeforeAnythingIsCopied()
    {
        File.Delete(Path.Combine(Path.GetDirectoryName(_picked)!, "amifldrv64.sys"));
        Assert.Throws<FileNotFoundException>(() => Scewin.Import(_picked));
        Assert.False(Directory.Exists(ToolDiscovery.Root));
    }

    [Fact]
    public void AScewinAlreadyInTheToolsFolderIsNeverReplaced()
    {
        var existing = Path.Combine(ToolDiscovery.Root, "Old", "SCEWIN_64.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(existing)!);
        File.WriteAllText(existing, "old");
        Assert.Throws<InvalidOperationException>(() => Scewin.Import(_picked));
        Assert.Equal("old", File.ReadAllText(existing));
        Assert.False(Directory.Exists(Scewin.ImportFolder));
    }
}
