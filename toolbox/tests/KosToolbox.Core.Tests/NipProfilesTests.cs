using System.Security.Cryptography;
using KosToolbox.Core.Gpu;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>The KOS driver profiles are embedded and pinned: the Toolbox imports exactly the reviewed bytes and downloads nothing for them.</summary>
public class NipProfilesTests
{
    static string SourceFolder() => Path.Combine(ImageImportTests.ImageRoot(), "..", "toolbox", "src", "KosToolbox.Core", "Resources", "Nip");

    [Theory]
    [InlineData("basic")]
    [InlineData("latency")]
    [InlineData("fps")]
    public void TheEmbeddedProfileHasThePinnedHashAndIsTheFileInTheRepository(string name)
    {
        var embedded = NipProfiles.Read(name); // throws when the bytes do not match the pin
        Assert.Equal(NipProfiles.Pins[name], Convert.ToHexString(SHA256.HashData(embedded)));
        Assert.Equal(File.ReadAllBytes(Path.Combine(SourceFolder(), name + ".nip")), embedded); // no line-ending conversion between checkout and build
    }

    [Fact]
    public void EveryProfileInTheFolderHasAPinAndEveryPinHasAFile()
    {
        var files = Directory.EnumerateFiles(SourceFolder(), "*.nip").Select(f => Path.GetFileNameWithoutExtension(f)!).OrderBy(x => x).ToList();
        Assert.Equal(NipProfiles.Names.OrderBy(x => x).ToList(), files);
    }

    [Theory]
    [InlineData("basic")]
    [InlineData("latency")]
    [InlineData("fps")]
    public void TheEmbeddedProfilesParse(string name)
    {
        var profiles = DriverSettings.ImportNip(new MemoryStream(NipProfiles.Read(name)));
        Assert.NotEmpty(profiles);
        Assert.All(profiles, p => { Assert.False(string.IsNullOrWhiteSpace(p.Profile)); Assert.NotEmpty(p.Settings); });
    }

    [Fact]
    public void ATamperedProfileIsRejected()
    {
        var bytes = NipProfiles.Read("basic");
        NipProfiles.Verify("basic", bytes); // the genuine bytes pass
        var tampered = (byte[])bytes.Clone();
        tampered[^10] ^= 1; // one bit
        var ex = Assert.Throws<InvalidOperationException>(() => NipProfiles.Verify("basic", tampered));
        Assert.Contains("pinned SHA-256", ex.Message);
        Assert.Throws<InvalidOperationException>(() => NipProfiles.Verify("basic", [.. bytes, (byte)' '])); // an appended space too
        Assert.Throws<ArgumentException>(() => NipProfiles.Read("../etc/passwd")); // only the three known names
        Assert.Throws<ArgumentException>(() => NipProfiles.Verify("other", bytes));
    }

    [Fact]
    public void ReadRefusesTamperedBytesFromWhereverTheyCome()
    {
        var genuine = NipProfiles.Load("basic");
        var saved = NipProfiles.Load;
        try
        {
            NipProfiles.Load = _ => [.. genuine, (byte)'x'];
            Assert.Throws<InvalidOperationException>(() => NipProfiles.Read("basic"));
            NipProfiles.Load = _ => genuine;
            Assert.Equal(genuine, NipProfiles.Read("basic"));
        }
        finally { NipProfiles.Load = saved; }
    }

    [Fact]
    public void TheToolboxNoLongerDownloadsFromTheHostRepository()
    {
        var root = Path.Combine(ImageImportTests.ImageRoot(), "..", "toolbox", "src");
        foreach (var f in Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories).Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")))
            Assert.DoesNotContain("vzsxytsxs/host", File.ReadAllText(f));
    }
}
