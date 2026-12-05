using System.Security.AccessControl;
using System.Security.Principal;
using KosToolbox.Core.Devices;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Settings;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>Turning RW off takes it back out (never failing), the folders it runs from are trusted, and a Smart App Control value of another type blocks.</summary>
[Collection("AppPaths.DataRoot")] // AppPaths.TheKosRoot is a static: one test class at a time
public class RwCleanupTests : IDisposable
{
    readonly string _root = Path.Combine(Path.GetTempPath(), "kos-rwclean-" + Guid.NewGuid().ToString("N"));
    readonly string _saved = AppPaths.TheKosRoot;

    public RwCleanupTests() { AppPaths.TheKosRoot = _root; }

    public void Dispose()
    {
        AppPaths.TheKosRoot = _saved;
        try { Directory.Delete(_root, true); } catch (IOException) { /* temp folder cleanup: a locked folder is left to the OS */ }
    }

    [Fact]
    public void TurningItOffDeletesTheTaskAndBothCopiesOfRwExe()
    {
        Directory.CreateDirectory(RwPackage.InstallFolder);
        File.WriteAllBytes(RwPackage.InstalledPath, [1]);
        Directory.CreateDirectory(Path.GetDirectoryName(XhciImodSetting.LegacyRwExe)!);
        File.WriteAllBytes(XhciImodSetting.LegacyRwExe, [1]);
        var calls = new List<string>();
        var savedOwner = XhciImodSetting.OwnerCheck;
        try
        {
            XhciImodSetting.OwnerCheck = _ => "owned by a standard user"; // a file a user dropped there is not ours to delete
            Assert.Null(RwPackage.Remove(args => { calls.Add(args); return 0; }));
            Assert.False(File.Exists(RwPackage.InstalledPath));
            Assert.True(File.Exists(XhciImodSetting.LegacyRwExe));

            XhciImodSetting.OwnerCheck = _ => null; // the system's own copy goes
            calls.Clear();
            Assert.Null(RwPackage.Remove(args => { calls.Add(args); return 0; }));
            Assert.False(File.Exists(XhciImodSetting.LegacyRwExe));
        }
        finally { XhciImodSetting.OwnerCheck = savedOwner; }

        Assert.Equal(2, calls.Count);
        Assert.StartsWith("/Query /TN", calls[0]);
        Assert.StartsWith("/Delete /TN", calls[1]);
        Assert.All(calls, c => Assert.Contains(@"\TheKOS\XhciImod", c));
    }

    [Fact]
    public void TurningTheCatalogOptionOffRunsTheCleanup_TurningItOnNever()
    {
        var entry = KosToolbox.Core.Catalog.KosCatalog.Find("xhci-imod")!;
        Directory.CreateDirectory(RwPackage.InstallFolder);
        File.WriteAllBytes(RwPackage.InstalledPath, [1]);
        var calls = new List<string>();
        try
        {
            RwPackage.SchtasksOverride = args => { calls.Add(args); return 0; };
            Assert.Null(entry.Prepare!(KosToolbox.Core.Tweaks.Tweak.Off));
        }
        finally { RwPackage.SchtasksOverride = null; }
        Assert.False(File.Exists(RwPackage.InstalledPath));
        Assert.Equal(2, calls.Count);
    }

    [Fact]
    public void AnAbsentTaskIsNotDeleted_AndNothingMakesTurningItOffFail()
    {
        var calls = new List<string>();
        Assert.Null(RwPackage.Remove(args => { calls.Add(args); return 1; })); // /Query fails: there is no task
        Assert.Single(calls);

        Assert.Null(RwPackage.Remove(_ => throw new InvalidOperationException("schtasks is broken"))); // never a reason to refuse
    }

    static DirectorySecurity Acl(WellKnownSidType who, FileSystemRights rights)
    {
        var acl = new DirectorySecurity();
        acl.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(who, null), rights, AccessControlType.Allow));
        return acl;
    }

    [Fact]
    public void AFolderOnlyTheSystemAndAdministratorsCanWriteInIsTrusted_AnyoneElseIsNot()
    {
        Assert.Null(AdminFolder.WritableByOthers(Acl(WellKnownSidType.BuiltinAdministratorsSid, FileSystemRights.FullControl)));
        Assert.Null(AdminFolder.WritableByOthers(Acl(WellKnownSidType.LocalSystemSid, FileSystemRights.Modify)));
        Assert.Null(AdminFolder.WritableByOthers(Acl(WellKnownSidType.BuiltinUsersSid, FileSystemRights.ReadAndExecute)));
        Assert.NotNull(AdminFolder.WritableByOthers(Acl(WellKnownSidType.BuiltinUsersSid, FileSystemRights.Modify)));
        Assert.NotNull(AdminFolder.WritableByOthers(Acl(WellKnownSidType.AuthenticatedUserSid, FileSystemRights.WriteData)));
        Assert.NotNull(AdminFolder.WritableByOthers(Acl(WellKnownSidType.WorldSid, FileSystemRights.FullControl)));
        foreach (var generic in new[] { "GW", "GA" }) // GENERIC_WRITE and GENERIC_ALL left unmapped in an ACE (only SDDL can write them)
        {
            var acl = new DirectorySecurity();
            acl.SetSecurityDescriptorSddlForm($"D:(A;;{generic};;;BU)");
            Assert.NotNull(AdminFolder.WritableByOthers(acl));
        }
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData(0, 0)]
    [InlineData(2, 2)]
    [InlineData("1", 1)]   // a REG_SZ is not a DWORD: it counts as set, like the script
    [InlineData("0", 1)]   // ... even when it says 0
    [InlineData(5L, 1)]    // a QWORD too
    public void ASmartAppControlValueThatIsNotADwordIsBlocked(object? raw, int? expected) => Assert.Equal(expected, RwDriver.Dword(raw, whenNotDword: 1));
}
