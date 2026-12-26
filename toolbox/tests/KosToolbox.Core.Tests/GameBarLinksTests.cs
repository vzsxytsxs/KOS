using System.Text.Json;
using KosToolbox.Core.Settings;
using Microsoft.Win32;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>ms-gamebar: and ms-gamingoverlay: links open nothing while the Game Bar is uninstalled, and are the Game Bar's again when it comes back.</summary>
public sealed class GameBarLinksTests : IDisposable
{
    const string GameBar = "Microsoft.XboxGamingOverlay_7.326.4151.0_x64__8wekyb3d8bbwe";
    static readonly string Systray = $"\"{Environment.SystemDirectory}\\systray.exe\"";
    readonly string _root = @"Software\KosToolboxTests\" + Guid.NewGuid().ToString("N");
    readonly (string, string) _saved = (GameBarLinks.Classes, GameBarLinks.Packages);

    public GameBarLinksTests() => (GameBarLinks.Classes, GameBarLinks.Packages) = (_root + @"\Classes", _root + @"\Packages");

    public void Dispose()
    {
        (GameBarLinks.Classes, GameBarLinks.Packages) = _saved;
        Registry.CurrentUser.DeleteSubKeyTree(_root, throwOnMissingSubKey: false);
    }

    void Set(string key, string name, string value) { using var k = Registry.CurrentUser.CreateSubKey($@"{_root}\{key}"); k.SetValue(name, value); }
    object? Get(string key, string name) { using var k = Registry.CurrentUser.OpenSubKey($@"{_root}\{key}"); return k?.GetValue(name); }
    void Install() => Registry.CurrentUser.CreateSubKey($@"{_root}\Packages\{GameBar}").Dispose();

    [Fact]
    public void WithoutTheGameBarBothLinksOpenNothing()
    {
        Set(@"Classes\ms-gamebar", "URL Protocol", ""); // what Windows leaves after the uninstall
        GameBarLinks.Sync();
        foreach (var link in new[] { "ms-gamebar", "ms-gamingoverlay" })
        {
            Assert.Equal("URL:" + link, Get($@"Classes\{link}", ""));
            Assert.Equal("", Get($@"Classes\{link}", "URL Protocol"));
            Assert.Equal("", Get($@"Classes\{link}", "NoOpenWith"));
            Assert.Equal(Systray, (string?)Get($@"Classes\{link}\shell\open\command", ""), ignoreCase: true);
        }
    }

    [Fact]
    public void AnInstalledGameBarIsNeverTouched()
    {
        Install();
        Set(@"Classes\ms-gamebar", "URL Protocol", "");
        GameBarLinks.Sync();
        Assert.Null(Get(@"Classes\ms-gamebar\shell\open\command", ""));
        Assert.Null(Get(@"Classes\ms-gamingoverlay", "URL Protocol"));
    }

    [Fact]
    public void ItFollowsTheGameBarBackAndForth()
    {
        GameBarLinks.Sync();
        Install();
        GameBarLinks.Sync();
        Assert.Null(Get(@"Classes\ms-gamebar\shell\open\command", ""));
        Assert.Null(Get(@"Classes\ms-gamebar", "NoOpenWith"));
        Assert.Equal("", Get(@"Classes\ms-gamebar", "URL Protocol")); // Windows' own mark stays
        Registry.CurrentUser.DeleteSubKeyTree($@"{_root}\Packages\{GameBar}"); // uninstalled again
        GameBarLinks.Sync();
        Assert.Equal(Systray, (string?)Get(@"Classes\ms-gamebar\shell\open\command", ""), ignoreCase: true);
    }

    [Fact]
    public void AnotherProgramsHandlerStays()
    {
        Set(@"Classes\ms-gamebar\shell\open\command", "", "other.exe");
        GameBarLinks.Sync();
        Install();
        GameBarLinks.Sync();
        Assert.Equal("other.exe", Get(@"Classes\ms-gamebar\shell\open\command", ""));
    }

    [Fact]
    public void TheImageRemovesTheGameBarAndSetsTheSameHandlerForEveryUser()
    {
        var data = Path.Combine(ImageImportTests.ImageRoot(), "..", "data", "image");
        using var components = JsonDocument.Parse(File.ReadAllText(Path.Combine(data, "components.json")));
        Assert.Contains(components.RootElement.GetProperty("appx").EnumerateArray(), a => a.GetProperty("displayName").GetString() == "Microsoft.XboxGamingOverlay");
        using var registry = JsonDocument.Parse(File.ReadAllText(Path.Combine(data, "registry.json")));
        foreach (var e in registry.RootElement.EnumerateArray().Where(e => e.GetProperty("key").GetString()!.StartsWith(@"Software\Classes\ms-gam")))
        {
            Assert.Equal(("USERLOGON", "string"), (e.GetProperty("hive").GetString(), e.GetProperty("type").GetString()));
            Set(e.GetProperty("key").GetString()!["Software\\".Length..], e.GetProperty("name").GetString()!, e.GetProperty("value").GetString()!);
        }
        string Dump() => string.Join("\n", from link in new[] { "ms-gamebar", "ms-gamingoverlay" }
            from v in new[] { (link, ""), (link, "URL Protocol"), (link, "NoOpenWith"), (link + @"\shell\open\command", "") }
            select $"{v}={Get(@"Classes\" + v.Item1, v.Item2) ?? "absent"}".ToLowerInvariant());
        var image = Dump();
        Registry.CurrentUser.DeleteSubKeyTree(_root + @"\Classes");
        GameBarLinks.Sync();
        Assert.DoesNotContain("absent", image);
        Assert.Equal(Dump(), image.Replace(@"c:\windows", Environment.GetFolderPath(Environment.SpecialFolder.Windows).ToLowerInvariant()));
    }
}
