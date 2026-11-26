using System.Text.RegularExpressions;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// Nothing downloads and runs code without a hash. The legacy updater (it ran a script fetched from a mutable branch) and the old NVIDIA tool
/// (it downloaded an executable without a hash) are gone from the image; these tests read the checkout and fail when a download appears
/// somewhere new, so a new one cannot slip in unreviewed. The Toolbox's known downloads from mutable branches are listed as debt: the
/// manifest work (Phase 2, item 2) empties that list, and the test then forces its removal.
/// </summary>
public class DownloadTripwireTests
{
    static string Repo() => Path.GetFullPath(Path.Combine(ImageImportTests.ImageRoot(), ".."));

    static readonly string[] DownloadPrimitives =
    [
        @"Invoke-WebRequest", @"Invoke-RestMethod", @"\biwr\b", @"DownloadFile", @"DownloadString", @"DownloadData", @"Start-BitsTransfer", @"bitsadmin",
        @"\bcurl(\.exe)?\b", @"\bwget\b", @"urlcache", @"Net\.WebClient", @"Net\.WebRequest", @"HttpClient", @"(mshta|regsvr32|rundll32)[^\r\n]*https?://",
        // (Invoke-Expression alone is not listed: it needs fetched text, which one of the primitives above would already show)
        @"\birm\b", @"Add-AppxPackage[^\r\n]*-Uri", @"\bwinget(\.exe)?\s+(install|upgrade|download)", @"\bchoco(late)?(\.exe)?\s+(install|upgrade)", @"msiexec[^\r\n]*https?://",
    ];

    // The URLs inside the Firefox installer: a second download added to it would pass the file-level allowance, so they are listed.
    static readonly string[] FirefoxInstallerUrls =
    [
        "https://product-details.mozilla.org/1.0/firefox_versions.json",
        "http://releases.mozilla.org/pub/${product}firefox/releases/$remote_version/win64/$lang/Firefox%20Setup%20$remote_version.exe",
        "https://ftp.mozilla.org/pub/${product}firefox/releases/$remote_version/SHA512SUMS",
        "https://addons.mozilla.org/firefox/downloads/latest/ublock-origin/11423598-latest.xpi",
        "https://addons.mozilla.org/firefox/downloads/file/4177101/fastforwardteam-0.2334.xpi",
    ];

    const string FirefoxInstaller = "Setup/1-Install-Browser/Firefox Installer.ps1";

    static IEnumerable<string> ImageScripts() =>
        Directory.EnumerateFiles(Path.Combine(Repo(), "image"), "*", SearchOption.AllDirectories)
            .Where(f => new[] { ".cmd", ".bat", ".ps1", ".psm1", ".psd1", ".vbs", ".js", ".wsf", ".hta" }.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase))
            .Where(f => !f.Replace('\\', '/').Contains("/ProgramData/TheKOS/tools/")); // third-party programs, not KOS scripts

    static string Rel(string path) => Path.GetRelativePath(Path.Combine(ImageImportTests.ImageRoot(), "src", "ProgramData", "TheKOS"), path).Replace('\\', '/');

    [Fact]
    public void TheLegacyUpdaterAndTheOldNvidiaToolAreGoneFromTheImage()
    {
        var names = Directory.EnumerateFiles(Path.Combine(Repo(), "image"), "*", SearchOption.AllDirectories).Select(Path.GetFileName).ToList();
        Assert.DoesNotContain("TheKOS Updater.cmd", names);
        Assert.DoesNotContain("nvidia_tool.cmd", names);
        Assert.DoesNotContain("update.cmd", names);
        // ... and nothing in the image or the toolbox's pinned scripts still points at them.
        foreach (var f in ImageScripts())
        {
            var text = File.ReadAllText(f);
            var name = Path.GetFileName(f);
            // nvidia-debloat.cmd keeps a comment about where it was converted from (its hash is pinned, so the comment stays)
            if (name == "nvidia-debloat.cmd") continue;
            // verify-iso.ps1 names them on purpose: it checks that they are NOT on a built image
            if (f.Replace('\\', '/').Contains("/image/tests/")) continue;
            Assert.DoesNotMatch(@"TheKOS Updater|latest_os\.txt|update_%latest_ver%|nvidia_tool", text);
        }
    }

    [Fact]
    public void OnlyTheFirefoxInstallerDownloadsInTheImage()
    {
        var offenders = new List<string>();
        foreach (var f in ImageScripts())
        {
            var text = File.ReadAllText(f);
            if (DownloadPrimitives.Any(p => Regex.IsMatch(text, p, RegexOptions.IgnoreCase))) offenders.Add(Rel(f));
        }
        Assert.Equal([FirefoxInstaller], offenders);
    }

    [Fact]
    public void TheFirefoxInstallerChecksTheHashBeforeItRunsTheSetup_AndNothingTurnsTheCheckOff()
    {
        var path = Path.Combine(Repo(), "image", "src", "ProgramData", "TheKOS", FirefoxInstaller.Replace('/', Path.DirectorySeparatorChar));
        var text = File.ReadAllText(path);
        var check = text.IndexOf("if ($local_SHA512 -ne $remote_SHA512)", StringComparison.Ordinal);
        var run = text.IndexOf("Start-Process -FilePath $setup_file", StringComparison.Ordinal);
        Assert.True(check > 0 && run > 0 && check < run, "the SHA-512 comparison must come before the setup is started");
        Assert.Contains("return 1", text[check..run]); // a mismatch stops: it does not fall through to the install
        // The installer has a switch that skips the check: nothing in the image may pass it.
        foreach (var f in ImageScripts().Where(f => !f.EndsWith("Firefox Installer.ps1", StringComparison.OrdinalIgnoreCase)))
            Assert.DoesNotContain("skip_hash_check", File.ReadAllText(f), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void TheFirefoxInstallerFetchesExactlyTheListedUrls()
    {
        var path = Path.Combine(Repo(), "image", "src", "ProgramData", "TheKOS", FirefoxInstaller.Replace('/', Path.DirectorySeparatorChar));
        var urls = Regex.Matches(File.ReadAllText(path), "https?://[^\"'\\s)`]+").Select(m => m.Value).Distinct().OrderBy(x => x, StringComparer.Ordinal).ToList();
        Assert.Equal(FirefoxInstallerUrls.OrderBy(x => x, StringComparer.Ordinal).ToList(), urls);
    }

    /// <summary>
    /// Downloads from a mutable place in the toolbox's source (a branch: main, master, refs/heads; or a moving release: latest, nightly): known
    /// debt, one entry each. A new one fails the test; so does an entry that no longer exists (remove it from the list when the download is
    /// pinned). Phase 2, item 2 empties this list, except the Setup program's own manifest, which is protected by its signature.
    /// It is a tripwire, not a proof: a URL built from pieces at runtime, or on another host, is not seen.
    /// </summary>
    static readonly string[] KnownMutableDownloads =
    [
        "toolbox/src/KosToolbox.Core/Catalog/KosCatalog.Nvidia.cs|https://raw.githubusercontent.com/vzsxytsxs/host/refs/heads/main/nv/",
        "toolbox/src/KosToolbox.Core/Drivers/NvidiaDriver.cs|https://raw.githubusercontent.com/pciutils/pciids/master/pci.ids",
        "toolbox/src/KosToolbox.Core/Setup/SetupCatalog.cs|https://raw.githubusercontent.com/SpotX-Official/SpotX/main/run.ps1",
        "toolbox/src/KosToolbox.Core/Setup/SetupCatalog.cs|https://raw.githubusercontent.com/microsoft/winget-pkgs/master/manifests/{path}/{version}/{id}.installer.yaml",
        "toolbox/src/KosToolbox.Core/Setup/SetupCatalog.cs|https://api.github.com/repos/{repo}/releases/latest",
        "toolbox/src/KosToolbox.Core/Debloat/DiscordDebloat.cs|https://github.com/GooseMod/OpenAsar/releases/download/nightly/app.asar",
        "toolbox/src/KosToolbox.Core/Debloat/DiscordDebloat.cs|https://github.com/Vencord/Installer/releases/latest/download/VencordInstallerCli.exe",
        "installer/KOS-Setup.iss|https://github.com/{#Repo}/releases/latest/download/", // by design: only the signed manifest is read from there
    ];

    [Fact]
    public void TheToolboxsMutableBranchDownloadsAreExactlyTheKnownOnes()
    {
        var repo = Repo();
        var found = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var root in new[] { "toolbox/src", "governor/src", "installer", "scripts", "shell", "image/building", ".github" })
        {
            var dir = Path.Combine(repo, root.Replace('/', Path.DirectorySeparatorChar));
            if (!Directory.Exists(dir)) continue;
            foreach (var f in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).Where(f => new[] { ".cs", ".ps1", ".py", ".iss", ".cmd", ".bat", ".yml", ".yaml", ".cpp", ".h" }.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase)))
            {
                if (f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") || f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")) continue;
                // Filter-list URLs written into the browsers' policies (uBlock Origin): the browser downloads them, the toolbox never does.
                if (Path.GetFileName(f) == "BrowserPolicies.Data.cs") continue;
                foreach (Match m in Regex.Matches(File.ReadAllText(f), "https?://[^\"'\\s)]*(?:githubusercontent\\.com|github\\.com)/[^\"'\\s)]*?/(?:main|master|refs/heads/[^/\"'\\s)]+|raw/refs/heads/[^/\"'\\s)]+)/?[^\"'\\s)]*"
                    + "|https?://[^\"'\\s)]*github\\.com/[^\"'\\s)]*/releases/(?:latest|download/(?:nightly|latest))[^\"'\\s)]*"
                    + "|https?://api\\.github\\.com/repos/[^\"'\\s)]*/releases/latest"))
                {
                    var rel = Path.GetRelativePath(repo, f).Replace('\\', '/');
                    // Exact match with the literal in the source: a prefix match would let a second file from the same folder through
                    // (for example the nvidiaProfileInspector.exe that the removed NVIDIA tool downloaded from the same host).
                    var known = KnownMutableDownloads.Select(k => k.Split('|')).FirstOrDefault(k => k[0] == rel && m.Value == k[1]);
                    found.Add(known is null ? rel + "|" + m.Value : known[0] + "|" + known[1]);
                }
            }
        }
        Assert.Equal(KnownMutableDownloads.OrderBy(x => x, StringComparer.Ordinal).ToList(), found.Where(f => KnownMutableDownloads.Contains(f)).ToList());
        var unknown = found.Where(f => !KnownMutableDownloads.Contains(f)).ToList();
        Assert.True(unknown.Count == 0, "a new download from a mutable branch (pin it to a version and a hash instead): " + string.Join("; ", unknown));
    }
}
