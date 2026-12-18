using KosToolbox.Core.Execution;
using KosToolbox.Core.Setup;
using KosToolbox.Core.Text;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// winget (Phase 21 item 2): what may reach winget's command line, how its answers are read (English and Portuguese only, nothing guessed),
/// its own settings, and the refusals before an install. Where winget is, who signed it and running it are seams.
/// </summary>
[Collection("Winget")] // the Winget seams are replaced here
public sealed class WingetTests : IDisposable
{
    readonly Func<string?> _location = Winget.InstallLocation;
    readonly Func<string, string?> _signer = Winget.SignerOf, _owner = Winget.OwnerProblemOf;
    readonly Func<bool> _appx = Winget.AppxOff;
    readonly Func<(string?, string?)> _locate = Winget.Locate;
    readonly Func<string> _settings = Winget.SettingsFile;
    readonly Func<string, string, TimeSpan, CancellationToken, Task<ProcessResult>> _run = Winget.Run;
    readonly string _dir = Path.Combine(Path.GetTempPath(), "kos-winget-test-" + Guid.NewGuid().ToString("N"));

    public WingetTests()
    {
        Directory.CreateDirectory(_dir);
        Winget.SettingsFile = () => Path.Combine(_dir, "LocalState", "settings.json"); // never the real one
        Directory.CreateDirectory(Path.Combine(_dir, "LocalState"));                    // App Installer makes LocalState when it is registered
    }

    public void Dispose()
    {
        Winget.InstallLocation = _location; Winget.SignerOf = _signer; Winget.OwnerProblemOf = _owner; Winget.AppxOff = _appx; Winget.Run = _run; Winget.Locate = _locate; Winget.SettingsFile = _settings;
        try { Directory.Delete(_dir, true); } catch (IOException) { /* a test still holds a file */ }
    }

    [Theory]
    [InlineData("Notepad++.Notepad++")]
    [InlineData("VB-Audio.Voicemeeter.Potato")]
    [InlineData("Microsoft.DotNet.DesktopRuntime.10")]
    [InlineData("ncyxie.Notepad-DOT-Qt")]
    [InlineData("ndd.Notepad--")]
    public void AcceptsWingetIds(string id) => Assert.Matches(Winget.Id(), id);

    [Theory]
    [InlineData("Notepad")]                 // one part only
    [InlineData("--force")]
    [InlineData("-a.b")]
    [InlineData("a..b")]
    [InlineData("a.b c")]
    [InlineData("a.b\"--force")]
    [InlineData("a.b;calc")]
    [InlineData("a.b/..")]
    [InlineData("Foo.Bar…")]                // cut by winget's table
    [InlineData("a.b\n")]
    public void RefusesWhatIsNotAnId(string id)
    {
        Assert.DoesNotMatch(Winget.Id(), id);
        Assert.Throws<ArgumentException>(() => Winget.InstallArgs(id));
        Assert.Throws<ArgumentException>(() => new ElevatedJob { WingetInstall = id }.Validate());
    }

    [Fact]
    public void CommandLinesUseOnlyTheWingetSource_AndNoCheckIsSkipped()
    {
        var all = new[] { Winget.SearchArgs("notepad"), Winget.ShowArgs("Notepad++.Notepad++"), Winget.InstallArgs("Notepad++.Notepad++"), Winget.ListArgs("Notepad++.Notepad++") };
        foreach (var args in all)
        {
            Assert.DoesNotContain("--force", args);
            Assert.DoesNotContain("--ignore-security-hash", args);
            Assert.DoesNotContain("--ignore-local-archive-malware-scan", args);
            Assert.Contains("--disable-interactivity", args);
        }
        Assert.All(all[..3], a => Assert.Contains("--source winget", a));
        // package agreements: only the install (the job that runs after the click)
        Assert.Equal(new[] { false, false, true, false }, all.Select(a => a.Contains("--accept-package-agreements")));
        Assert.Equal("install --id Notepad++.Notepad++ --exact --source winget --silent --accept-package-agreements --disable-interactivity", all[2]);
        Assert.Equal("search --query \"visual studio\" --source winget --disable-interactivity", Winget.SearchArgs("visual studio"));
    }

    [Theory]
    [InlineData("notepad++", true)]
    [InlineData("Visual Studio Code", true)]
    [InlineData("é", false)]
    [InlineData("-h", false)]
    [InlineData("a\"b", false)]
    [InlineData("a&b", false)]
    [InlineData("x", false)]
    public void ChecksTheSearchText(string query, bool ok) => Assert.Equal(ok, Winget.Query().IsMatch(query));

    const string Spinner = "\r   - \r   \\ \r   | \r                                                                                                                        \r";

    [Fact]
    public void ReadsTheSearchTable()
    {
        var output = Spinner + "Name                 Id                             Version    Match\n" +
                     "------------------------------------------------------------------------\n" +
                     "Notepad++            Notepad++.Notepad++            8.9.9.1    Tag: notepad\n" +
                     "Programmer's Notepad SimonSteele.ProgrammersNotepad 2.4.2      \n" +
                     "Very long name here  Someone.WithAVeryLongPackage…  1.0        \n" +
                     "Short                A.B                            \n";
        var list = Winget.ParseSearch(output)!;
        Assert.Equal(new[] { new WingetResult("Notepad++", "Notepad++.Notepad++", "8.9.9.1"), new WingetResult("Programmer's Notepad", "SimonSteele.ProgrammersNotepad", "2.4.2"),
                             new WingetResult("Short", "A.B", "") }, list);
    }

    [Fact]
    public void ReadsThePortugueseTable_AndNoOther()
    {
        string pt;
        pt = "Nome      ID                  Versão  Correspondência\n------------------------------------------------\nNotepad++ Notepad++.Notepad++ 8.9.9.1 Tag: notepad\n";
        Assert.Equal("Notepad++.Notepad++", Assert.Single(Winget.ParseSearch(pt)!).Id);
        Assert.Null(Winget.ParseSearch("Name      Kennung             Version\n------------------------------------------------\nNotepad++ Notepad++.Notepad++ 8.9.9.1\n"));
        Assert.Null(Winget.ParseSearch("No package found matching input criteria.\n"));
    }

    const string ShowEn = "\r   - \r                    \rFound Notepad++ [Notepad++.Notepad++]\nVersion: 8.9.9.1\nPublisher: Notepad++ Team\nPublisher Url: https://notepad-plus-plus.org/\n" +
                          "Description:\n  Notepad++ is a free source code editor.\n  Version: not this one\nLicense: GPL-3.0-or-later\n" +
                          "License Url: https://github.com/notepad-plus-plus/notepad-plus-plus/blob/HEAD/LICENSE\nInstaller:\n  Installer Type: nullsoft\n";

    [Fact]
    public void ReadsShow_InEnglishAndPortuguese()
    {
        Assert.Equal(new WingetDetails("Notepad++.Notepad++", "Notepad++ Team", "8.9.9.1", "GPL-3.0-or-later", "https://github.com/notepad-plus-plus/notepad-plus-plus/blob/HEAD/LICENSE"),
            Winget.ParseShow(ShowEn, "Notepad++.Notepad++"));
        var pt = "Encontrado Notepad++ [Notepad++.Notepad++]\nVersão: 8.9.9.1\nFornecedor: Notepad++ Team\nLicença: GPL-3.0-or-later\nURL da licença: https://example.org/LICENSE\n";
        Assert.Equal(new WingetDetails("Notepad++.Notepad++", "Notepad++ Team", "8.9.9.1", "GPL-3.0-or-later", "https://example.org/LICENSE"), Winget.ParseShow(pt, "Notepad++.Notepad++"));
    }

    [Fact]
    public void ShowIsRefusedForAnotherPackage_OrUnknownLabels_AndKeepsOnlyHttpsLicenseLinks()
    {
        Assert.Null(Winget.ParseShow(ShowEn, "Other.Package"));
        Assert.Null(Winget.ParseShow("Gefunden Notepad++ [Notepad++.Notepad++]\nHerausgeber: Notepad++ Team\n", "Notepad++.Notepad++"));
        Assert.Null(Winget.ParseShow(ShowEn.Replace("https://github.com", "http://github.com"), "Notepad++.Notepad++")!.LicenseUrl);
        Assert.Null(Winget.ParseShow(ShowEn.Replace("https://github.com/notepad-plus-plus/notepad-plus-plus/blob/HEAD/LICENSE", "javascript:alert(1)"), "Notepad++.Notepad++")!.LicenseUrl);
    }

    [Fact]
    public void Settings_AreMergedIntoWhatIsThere_AndReadBack()
    {
        var path = Path.Combine(_dir, "LocalState", "settings.json");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "{\n  // the user's own\n  \"visual\": { \"progressBar\": \"rainbow\" },\n  \"telemetry\": { \"disable\": false },\n}\n");
        Assert.Null(Winget.EnsureSettings(path));
        var json = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(path))!;
        Assert.Equal("rainbow", (string?)json["visual"]!["progressBar"]);
        Assert.True((bool)json["telemetry"]!["disable"]!);
        Assert.Equal("wininet", (string?)json["network"]!["downloader"]);
        // already right: not rewritten
        var before = File.GetLastWriteTimeUtc(path);
        File.SetLastWriteTimeUtc(path, before.AddDays(-1));
        Assert.Null(Winget.EnsureSettings(path));
        Assert.Equal(before.AddDays(-1), File.GetLastWriteTimeUtc(path));
        // missing file: created
        File.Delete(path);
        Assert.Null(Winget.EnsureSettings(path));
        Assert.Contains("wininet", File.ReadAllText(path));
    }

    [Fact]
    public void Settings_ThatCantBeRead_RefuseTheInstall()
    {
        var path = Path.Combine(_dir, "settings.json");
        File.WriteAllText(path, "{ not json");
        var problem = Winget.EnsureSettings(path)!;
        Assert.StartsWith(Txt.WingetSettingsUnreadable(path, "")[..20], problem);
        Assert.Equal("{ not json", File.ReadAllText(path)); // left as it was
        // a section that isn't an object is replaced by one
        File.WriteAllText(path, "{ \"telemetry\": 5 }");
        Assert.Null(Winget.EnsureSettings(path));
    }

    [Fact]
    public void AdminSettings_ThatSkipACheck_RefuseTheInstall()
    {
        const string ok = "{\"$schema\":\"x\",\"adminSettings\":{\"BypassCertificatePinningForMicrosoftStore\":false,\"InstallerHashOverride\":false,\"LocalArchiveMalwareScanOverride\":false,\"LocalManifestFiles\":true},\"userSettingsFile\":\"C:\\\\x\"}";
        Assert.Null(Winget.AdminSettingsProblem(ok));
        Assert.Equal(Txt.WingetAdminSettingOn("InstallerHashOverride"), Winget.AdminSettingsProblem(ok.Replace("\"InstallerHashOverride\":false", "\"InstallerHashOverride\":true")));
        Assert.Equal(Txt.WingetAdminSettingOn("LocalArchiveMalwareScanOverride"), Winget.AdminSettingsProblem(ok.Replace("\"LocalArchiveMalwareScanOverride\":false", "\"LocalArchiveMalwareScanOverride\":true")));
        Assert.Equal(Txt.WingetUnreadable, Winget.AdminSettingsProblem("{\"userSettingsFile\":\"x\"}"));
        Assert.Equal(Txt.WingetUnreadable, Winget.AdminSettingsProblem("nothing"));
    }

    [Fact]
    public void TheWingetSource_MustBeMicrosofts()
    {
        const string list = "Name    Argument                                      Explicit\n--------------------------------------------------------------\nmsstore https://storeedgefd.dsx.mp.microsoft.com/v9.0 false\nwinget  https://cdn.winget.microsoft.com/cache        false\n";
        Assert.Null(Winget.SourceProblem(list));
        Assert.Equal(Txt.WingetSourceChanged, Winget.SourceProblem(list.Replace("https://cdn.winget.microsoft.com/cache", "https://cdn.winget.example.com/cache")));
        Assert.Equal(Txt.WingetSourceChanged, Winget.SourceProblem(list.Replace("cache       ", "cache.evil/ ")));
        Assert.Equal(Txt.WingetSourceChanged, Winget.SourceProblem(""));
    }

    [Fact]
    public void Find_SaysWhyWingetCantBeUsed()
    {
        Winget.AppxOff = () => true;
        Assert.Equal((null, Txt.WingetAppxOff), Winget.Find());
        Winget.AppxOff = () => false;
        Winget.InstallLocation = () => null;
        Assert.Equal((null, Txt.WingetMissing), Winget.Find());
        // a winget.exe outside WindowsApps (a planted package folder)
        File.WriteAllText(Path.Combine(_dir, "winget.exe"), "");
        Winget.InstallLocation = () => _dir;
        Assert.Equal((null, Txt.WingetWrongPlace(Path.Combine(_dir, "winget.exe"))), Winget.Find());
    }

    [Fact]
    public void Find_WantsMicrosoftsSignature_AndAnAdminOwner()
    {
        var (real, _) = (_location() is { } dir ? Path.Combine(dir, "winget.exe") : null, 0);
        if (real is null || !File.Exists(real)) return; // App Installer isn't on this machine (some CI images)
        Winget.AppxOff = () => false;
        Winget.SignerOf = _ => "Someone Else";
        Assert.Equal((null, Txt.WingetWrongSigner(real, "Someone Else")), Winget.Find());
        Winget.SignerOf = _ => null;
        Assert.Equal((null, Txt.WingetWrongSigner(real, null)), Winget.Find());
        Winget.SignerOf = _ => Winget.Publisher;
        Winget.OwnerProblemOf = p => "owned by a user";
        Assert.Equal((null, "owned by a user"), Winget.Find());
        Winget.OwnerProblemOf = _ => null;
        Assert.Equal((real, null), Winget.Find());
    }

    [Fact]
    public async Task Search_SaysWhy_AndNeverRunsWingetForABadQuery()
    {
        var calls = new List<string>();
        Winget.Locate = () => (null, Txt.WingetAppxOff);
        Assert.Equal(Txt.WingetAppxOff, (await Winget.SearchAsync("notepad", default)).Problem);
        Winget.Locate = () => (@"C:\x\winget.exe", null);
        var code = 0; var output = "";
        Winget.Run = (e, a, t, ct) => { calls.Add(a); return Task.FromResult(new ProcessResult(code, output, false)); };
        Assert.Equal(Txt.WingetBadQuery, (await Winget.SearchAsync("-h", default)).Problem);
        Assert.Empty(calls);
        code = Winget.NoPackage;
        Assert.Equal((0, (string?)null), Count(await Winget.SearchAsync("nothing here", default)));
        code = unchecked((int)0x80072EFD);
        Assert.Equal(Txt.WingetNoNetwork, (await Winget.SearchAsync("notepad", default)).Problem);
        code = 0; output = "garbage";
        Assert.Equal(Txt.WingetUnreadable, (await Winget.SearchAsync("notepad", default)).Problem);
        output = "Name      Id                  Version\n----------------------------------------\nNotepad++ Notepad++.Notepad++ 8.9.9.1\n";
        Assert.Equal((1, (string?)null), Count(await Winget.SearchAsync(" notepad ", default)));
        Assert.Equal(Winget.SearchArgs("notepad"), calls[^1]);
        Assert.Contains("wininet", File.ReadAllText(Winget.SettingsFile())); // winget's settings were set before it ran
        // settings that can't be set: winget isn't run
        File.WriteAllText(Winget.SettingsFile(), "{ broken");
        var before = calls.Count;
        Assert.StartsWith(Txt.WingetSettingsUnreadable(Winget.SettingsFile(), "")[..20], (await Winget.SearchAsync("notepad", default)).Problem);
        Assert.Equal(before, calls.Count);
    }

    [Fact]
    public void APinnedCardWithAWingetId_StillDownloadsThePin_AndTheFirstBootAssistantNeverUsesWinget()
    {
        var firefox = SetupCatalog.Find("firefox")!;
        Assert.Equal("Mozilla.Firefox", firefox.Winget);
        Assert.False(firefox.InstallsThroughWinget);
        Assert.NotNull(firefox.Resolve);
        Assert.Equal(DownloadManifest.Unavailable("firefox"), firefox.UnavailableReason);
        var chrome = SetupCatalog.Find("chrome")!;
        Assert.True(chrome.InstallsThroughWinget);
        Assert.Null(chrome.UnavailableReason);
        Assert.Throws<InvalidOperationException>(() => FirstBoot.Validate(["chrome"])); // the assistant installs by itself: pinned downloads only
        // the former Chocolatey cards, each with the winget id of the same program
        Assert.Equal(25, SetupCatalog.All.Count(a => a.InstallsThroughWinget));
    }

    /// <summary>The real winget of this PC (KOS_REAL_WINGET=1; KOS_REAL_WINGET_OUT names a file for what it answered). Off in CI.</summary>
    [Fact]
    public async Task RealWinget_FoundSearchedAndShown_OnlyWhenAsked()
    {
        if (Environment.GetEnvironmentVariable("KOS_REAL_WINGET") != "1") return;
        Winget.SettingsFile = _settings; // the real settings file (its two values are the ones the user approved)
        var log = new System.Text.StringBuilder();
        var (exe, problem) = Winget.Find();
        log.AppendLine($"Find: {exe} / {problem}");
        Assert.Null(problem);
        var (results, searchProblem) = await Winget.SearchAsync("notepad++", default);
        log.AppendLine($"Search notepad++: {results.Count} results, problem {searchProblem}");
        foreach (var r in results.Take(5)) log.AppendLine($"  {r}");
        Assert.Null(searchProblem);
        Assert.Contains(results, r => r.Id == "Notepad++.Notepad++");
        var (none, noneProblem) = await Winget.SearchAsync("zzqqxxkosnothing", default);
        log.AppendLine($"Search nothing: {none.Count} results, problem {noneProblem}");
        var (details, showProblem) = await Winget.ShowAsync("Notepad++.Notepad++", default);
        log.AppendLine($"Show: {details} / {showProblem}");
        Assert.True(details is not null || showProblem is not null);
        if (Environment.GetEnvironmentVariable("KOS_REAL_WINGET_OUT") is { } file) File.WriteAllText(file, log.ToString());
    }

    /// <summary>
    /// A real install through the elevated job's own entry (KOS_REAL_WINGET_INSTALL=&lt;winget id&gt;, from an elevated shell): the payload the
    /// Toolbox sends, validated and run as --elevated-job would. Uninstalling afterwards is up to whoever ran it. Off in CI.
    /// </summary>
    [Fact]
    public async Task RealWinget_InstallThroughTheElevatedJob_OnlyWhenAsked()
    {
        if (Environment.GetEnvironmentVariable("KOS_REAL_WINGET_INSTALL") is not { Length: > 0 } id) return;
        Winget.SettingsFile = _settings;
        var payload = Convert.ToBase64String(System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(new ElevatedJob { WingetInstall = id }));
        var code = await ElevatedJob.ExecuteFromArgumentAsync(payload);
        if (Environment.GetEnvironmentVariable("KOS_REAL_WINGET_OUT") is { } file) File.WriteAllText(file, $"elevated job winget {id}: exit {code}\n");
        Assert.Equal(ElevatedJob.ExitOk, code);
    }

    /// <summary>What "winget settings export" answers with nothing that skips a check, naming the settings file KOS checks.</summary>
    string ExportOk => "{\"adminSettings\":{\"BypassCertificatePinningForMicrosoftStore\":false,\"InstallerHashOverride\":false,\"LocalArchiveMalwareScanOverride\":false},\"userSettingsFile\":"
        + System.Text.Json.JsonSerializer.Serialize(Winget.SettingsFile()) + "}";
    const string SourcesOk = "Name   Argument                               Explicit\n------------------------------------------------\nwinget https://cdn.winget.microsoft.com/cache false\n";

    /// <summary>The install job with a fake winget: what it answers to each command line; returns the code and the command lines it was given.</summary>
    async Task<(int Code, List<string> Calls)> Install(string? export = null, string sources = SourcesOk, int installCode = 0, int listCode = 0, Action? duringInstall = null)
    {
        export ??= ExportOk;
        var calls = new List<string>();
        var keepTemp = Winget.WindowsTemp;
        Winget.WindowsTemp = Path.Combine(_dir, "WinTemp");
        Winget.Locate = () => (@"C:\x\winget.exe", null);
        Winget.Run = (_, args, _, _) =>
        {
            calls.Add(args);
            if (args.StartsWith("install", StringComparison.Ordinal)) duringInstall?.Invoke();
            var r = args.StartsWith("settings export", StringComparison.Ordinal) ? new ProcessResult(0, export, false)
                : args.StartsWith("source list", StringComparison.Ordinal) ? new ProcessResult(0, sources, false)
                : args.StartsWith("install", StringComparison.Ordinal) ? new ProcessResult(installCode, "", false)
                : new ProcessResult(listCode, listCode == 0 ? "Name Id\n----\nFoo Foo.Bar 1.0\n" : "No installed package found", false);
            return Task.FromResult(r);
        };
        try { return (await Winget.InstallAsync("Foo.Bar", default), calls); }
        finally
        {
            if (Directory.Exists(Winget.WindowsTemp)) // made with its own ACL: open it again so the test folder can go
            {
                var open = new System.Security.AccessControl.DirectorySecurity();
                open.SetSecurityDescriptorSddlForm("D:(A;OICI;FA;;;WD)");
                new DirectoryInfo(Winget.WindowsTemp).SetAccessControl(open);
            }
            Winget.WindowsTemp = keepTemp;
        }
    }

    [Fact]
    public async Task InstallJob_InstallsOnlyAfterEveryCheck_AndCountsOnlyWhatWingetListsAfterwards()
    {
        var (code, calls) = await Install();
        Assert.Equal(ElevatedJob.ExitOk, code);
        Assert.Equal(new[] { "settings export", "source list --disable-interactivity", Winget.InstallArgs("Foo.Bar"), Winget.ListArgs("Foo.Bar") }, calls);
        Assert.Contains("wininet", File.ReadAllText(Winget.SettingsFile()));   // winget's settings were set first
        Assert.True(Directory.Exists(Path.Combine(_dir, "WinTemp")));            // a missing Windows\Temp is made before the install

        (code, _) = await Install(listCode: Winget.NoPackage);                    // the installer said OK but winget doesn't list it
        Assert.Equal(ElevatedJob.ExitFailed, code);
        (code, _) = await Install(installCode: 1, listCode: Winget.NoPackage);
        Assert.Equal(ElevatedJob.ExitFailed, code);
    }

    [Theory]
    [InlineData("InstallerHashOverride")]
    [InlineData("LocalArchiveMalwareScanOverride")]
    public async Task InstallJob_IsRefusedWhenAnAdminSettingSkipsACheck_BeforeAnythingInstalls(string setting)
    {
        var (code, calls) = await Install(export: ExportOk.Replace($"\"{setting}\":false", $"\"{setting}\":true"));
        Assert.Equal(ElevatedJob.ExitRefused, code);
        Assert.DoesNotContain(calls, c => c.StartsWith("install", StringComparison.Ordinal));
    }

    [Fact]
    public async Task InstallJob_IsRefusedWhenTheWingetSourceIsntMicrosofts_OrWingetCantBeUsed()
    {
        var (code, calls) = await Install(sources: SourcesOk.Replace("cdn.winget.microsoft.com", "cdn.example.com"));
        Assert.Equal(ElevatedJob.ExitRefused, code);
        Assert.DoesNotContain(calls, c => c.StartsWith("install", StringComparison.Ordinal));
        Winget.Locate = () => (null, Txt.WingetMissing);
        Assert.Equal(ElevatedJob.ExitRefused, await Winget.InstallAsync("Foo.Bar", default));
        File.WriteAllText(Winget.SettingsFile(), "{ broken");                    // settings that can't be set: refused too
        (code, calls) = await Install();
        Assert.Equal(ElevatedJob.ExitRefused, code);
        Assert.Empty(calls);
    }

    [Fact]
    public void ManifestLinks_PointAtWingetPkgs()
    {
        Assert.Equal("https://github.com/microsoft/winget-pkgs/tree/HEAD/manifests/n/Notepad++/Notepad++", Winget.ManifestUrl("Notepad++.Notepad++"));
        Assert.Equal("https://github.com/microsoft/winget-pkgs/tree/HEAD/manifests/v/VB-Audio/Voicemeeter/Potato", Winget.ManifestUrl("VB-Audio.Voicemeeter.Potato"));
        Assert.Throws<ArgumentException>(() => Winget.ManifestUrl("../x"));
    }

    static (int, string?) Count((IReadOnlyList<WingetResult> Results, string? Problem) r) => (r.Results.Count, r.Problem);

    [Fact]
    public void Settings_UnderALink_AreNeitherReadNorWritten()
    {
        // the file is in the user's profile and the elevated job writes it: a junction on the way could send that write anywhere
        var elsewhere = Path.Combine(_dir, "elsewhere");
        Directory.CreateDirectory(elsewhere);
        Directory.Delete(Path.Combine(_dir, "LocalState"));
        TestLinks.Junction(Path.Combine(_dir, "LocalState"), elsewhere);
        var path = Winget.SettingsFile();
        Assert.Equal(Txt.FolderIsLink(Path.GetDirectoryName(path)!), Winget.EnsureSettings(path));
        Assert.Empty(Directory.GetFiles(elsewhere));
        Directory.Delete(Path.Combine(_dir, "LocalState"));
        // the file itself a link (a junction named settings.json stands in for a file symlink, which needs a privilege)
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        TestLinks.Junction(path, elsewhere);
        Assert.NotNull(Winget.EnsureSettings(path));
        Assert.Empty(Directory.GetFiles(elsewhere));
        Directory.Delete(path);
        // a file symlink in its place (creating one needs a privilege or Developer Mode: skipped without it)
        var target = Path.Combine(elsewhere, "target.json");
        File.WriteAllText(target, "{}");
        try { File.CreateSymbolicLink(path, target); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { target = null; }
        if (target is not null)
        {
            Assert.Equal(Txt.FolderIsLink(path), Winget.EnsureSettings(path));
            Assert.Equal("{}", File.ReadAllText(target));                          // the link's target was not written
            File.Delete(path);
        }
        // a hard link in its place: one file under two names, so a write would land in the other one too
        var other = Path.Combine(elsewhere, "other.json");
        File.WriteAllText(other, "{}");
        using (var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/c mklink /H \"{path}\" \"{other}\"") { CreateNoWindow = true, UseShellExecute = false })!) p.WaitForExit();
        Assert.True(File.Exists(path));
        Assert.Equal(Txt.FolderIsLink(path), Winget.EnsureSettings(path));
        Assert.Equal("{}", File.ReadAllText(other));
        File.Delete(path);
        // LocalState missing: not made by KOS (App Installer makes it), so nothing is created on the way to it
        Directory.Delete(Path.GetDirectoryName(path)!);
        Assert.NotNull(Winget.EnsureSettings(path));
        Assert.False(Directory.Exists(Path.GetDirectoryName(path)));
    }

    [Fact]
    public void Settings_FolderTurnedIntoAMountPointAfterItsCheck_NothingIsCreatedOnTheOtherSide()
    {
        // the review's race: after LocalState is checked, the user empties it and makes it a mount point to another folder; the file is then
        // opened relative to the checked folder's handle, never by path again, so nothing is made (or written) behind the mount point
        var path = Winget.SettingsFile();
        var localState = Path.GetDirectoryName(path)!;
        var elsewhere = Path.Combine(_dir, "elsewhere");
        Directory.CreateDirectory(elsewhere);
        Exception? swap = null;
        Winget.SettingsHandle.AfterFolderCheck = dir => swap = Record.Exception(() => SetMountPoint(dir, elsewhere));
        string? problem;
        try { problem = Winget.EnsureSettings(path); }
        finally { Winget.SettingsHandle.AfterFolderCheck = null; }
        Assert.Null(swap);                                                         // the swap itself worked
        Assert.Equal(Txt.FolderIsLink(path), problem);
        Assert.True(new DirectoryInfo(localState).Attributes.HasFlag(FileAttributes.ReparsePoint));
        Assert.False(File.Exists(Path.Combine(elsewhere, "settings.json")));       // nothing created through it
        Directory.Delete(localState);                                              // removes the mount point only
    }

    /// <summary>Makes the existing empty folder <paramref name="dir"/> a mount point to <paramref name="target"/> (what a standard user can do to a folder they own).</summary>
    static void SetMountPoint(string dir, string target)
    {
        var substitute = System.Text.Encoding.Unicode.GetBytes(@"\??\" + Path.GetFullPath(target) + @"\");
        var data = new byte[8 + substitute.Length + 2 + 2];                       // offsets/lengths, substitute name + NUL, empty print name + NUL
        BitConverter.GetBytes((ushort)0).CopyTo(data, 0);
        BitConverter.GetBytes((ushort)substitute.Length).CopyTo(data, 2);
        BitConverter.GetBytes((ushort)(substitute.Length + 2)).CopyTo(data, 4);
        BitConverter.GetBytes((ushort)0).CopyTo(data, 6);
        substitute.CopyTo(data, 8);
        var buffer = new byte[8 + data.Length];
        BitConverter.GetBytes(0xA0000003u).CopyTo(buffer, 0);                     // IO_REPARSE_TAG_MOUNT_POINT
        BitConverter.GetBytes((ushort)data.Length).CopyTo(buffer, 4);
        data.CopyTo(buffer, 8);
        using var h = CreateFileW(dir, 0x40000000, 7, IntPtr.Zero, 3, 0x02000000 | 0x00200000, IntPtr.Zero);
        if (h.IsInvalid) throw new System.ComponentModel.Win32Exception();
        if (!DeviceIoControl(h, 0x000900A4, buffer, buffer.Length, IntPtr.Zero, 0, out _, IntPtr.Zero)) throw new System.ComponentModel.Win32Exception(); // FSCTL_SET_REPARSE_POINT
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
    static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);

    [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
    static extern bool DeviceIoControl(Microsoft.Win32.SafeHandles.SafeFileHandle device, uint code, byte[] input, int inputSize, IntPtr output, int outputSize, out int returned, IntPtr overlapped);

    [Fact]
    public async Task InstallJob_HoldsTheSettings_SoNothingChangesThemOrMovesTheirFolderUntilWingetIsDone()
    {
        // the checked settings are what winget reads: while it installs, the file can't be written and no folder above it renamed
        var path = Winget.SettingsFile();
        var app = Path.GetDirectoryName(Path.GetDirectoryName(path)!)!;
        Exception? write = null, moveFolder = null, moveFamily = null;
        string? readByWinget = null;
        var (code, _) = await Install(duringInstall: () =>
        {
            readByWinget = File.ReadAllText(path);                               // winget itself can still read them
            write = Record.Exception(() => File.WriteAllText(path, "{ \"installBehavior\": { \"defaultInstallRoot\": \"C:/Users/Public\" } }"));
            moveFolder = Record.Exception(() => Directory.Move(Path.GetDirectoryName(path)!, path + ".moved"));
            moveFamily = Record.Exception(() => Directory.Move(app, app + ".moved"));
        });
        Assert.Equal(ElevatedJob.ExitOk, code);
        Assert.Contains("wininet", readByWinget);
        Assert.IsAssignableFrom<IOException>(write);
        Assert.NotNull(moveFolder);
        Assert.NotNull(moveFamily);
        Assert.DoesNotContain("defaultInstallRoot", File.ReadAllText(path));
        File.WriteAllText(path, File.ReadAllText(path));                         // released afterwards
    }

    [Theory]
    [InlineData("portablePackageUserRoot")]
    [InlineData("portablePackageMachineRoot")]
    [InlineData("defaultInstallRoot")]
    public async Task InstallJob_IsRefusedWhenWingetsSettingsSetAnInstallFolder(string setting)
    {
        var path = Winget.SettingsFile();
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, $"{{ \"installBehavior\": {{ \"{setting}\": \"D:/x\" }} }}");
        Assert.Equal(Txt.WingetInstallRootSet(setting), Winget.InstallRootProblem(File.ReadAllText(path)));
        var (code, calls) = await Install();
        Assert.Equal(ElevatedJob.ExitRefused, code);
        Assert.Empty(calls);                                                     // refused before winget runs
        File.WriteAllText(path, "{ \"installBehavior\": { \"preferences\": { \"scope\": \"machine\" } } }");
        Assert.Null(Winget.InstallRootProblem(File.ReadAllText(path)));
    }

    [Fact]
    public async Task InstallJob_IsRefusedWhenWingetMightNotParseItsSettings()
    {
        // winget falls back to other settings when it can't parse these: what KOS checked must be what winget reads
        File.WriteAllText(Winget.SettingsFile(), "{ \"telemetry\": { \"disable\": true }, \"network\": { \"downloader\": \"wininet\" }, \"network\": { } }"); // a repeated key
        var (code, calls) = await Install();
        Assert.Equal(ElevatedJob.ExitRefused, code);
        Assert.Empty(calls);
    }

    [Fact]
    public async Task Settings_WithATrailingComma_AreRewrittenAsStrictJson()
    {
        // right values but a trailing comma, which KOS reads and winget may not: rewritten as strict JSON, then installed
        File.WriteAllText(Winget.SettingsFile(), "{ \"telemetry\": { \"disable\": true }, \"network\": { \"downloader\": \"wininet\" }, }");
        var (code, _) = await Install();
        Assert.Equal(ElevatedJob.ExitOk, code);
        System.Text.Json.JsonDocument.Parse(File.ReadAllText(Winget.SettingsFile())).Dispose(); // strict now
        // comments (winget's own template has them) are kept: not rewritten
        const string withComments = "{\n  // winget's own template has comments\n  \"telemetry\": { \"disable\": true }, \"network\": { \"downloader\": \"wininet\" } }";
        File.WriteAllText(Winget.SettingsFile(), withComments);
        (code, _) = await Install();
        Assert.Equal(ElevatedJob.ExitOk, code);
        Assert.Equal(withComments, File.ReadAllText(Winget.SettingsFile()));
    }

    [Fact]
    public async Task InstallJob_IsRefusedWhenWingetReadsAnotherSettingsFile()
    {
        var other = ExportOk.Replace(System.Text.Json.JsonSerializer.Serialize(Winget.SettingsFile()), "\"C:/Users/Public/settings.json\"");
        Assert.Equal(Txt.WingetSettingsElsewhere("C:/Users/Public/settings.json", Winget.SettingsFile()), Winget.SettingsFileProblem(other, Winget.SettingsFile()));
        Assert.Null(Winget.SettingsFileProblem(ExportOk, Winget.SettingsFile()));
        Assert.Null(Winget.SettingsFileProblem(ExportOk, Winget.SettingsFile().ToUpperInvariant()));
        var (code, calls) = await Install(export: other);
        Assert.Equal(ElevatedJob.ExitRefused, code);
        Assert.DoesNotContain(calls, c => c.StartsWith("install", StringComparison.Ordinal));
        (code, _) = await Install(export: "{\"adminSettings\":{}}");          // not named at all
        Assert.Equal(ElevatedJob.ExitRefused, code);
    }

    [Fact]
    public void ElevatedSide_RefusesTheWingetIdOfAProgramKosPins()
    {
        var pinned = SetupCatalog.All.Where(a => a.Winget is not null && !a.InstallsThroughWinget).Select(a => a.Winget!).ToList();
        Assert.Contains("Notepad++.Notepad++", pinned);
        foreach (var id in pinned.Append("mozilla.firefox"))
            Assert.Throws<ArgumentException>(() => new ElevatedJob { WingetInstall = id }.Validate());
        new ElevatedJob { WingetInstall = "Google.Chrome" }.Validate();         // a card that installs through winget
        new ElevatedJob { WingetInstall = "voidtools.Everything" }.Validate();  // a More programs result
    }

    [Fact]
    public void WindowsTemp_IsRecreatedWithItsOwnAcl()
    {
        var keep = Winget.WindowsTemp;
        try
        {
            Winget.WindowsTemp = Path.Combine(_dir, "Temp");
            Winget.EnsureWindowsTemp();
            var acl = new DirectoryInfo(Winget.WindowsTemp).GetAccessControl();
            Assert.True(acl.AreAccessRulesProtected); // not inherited
            static string[] Aces(string sddl) => System.Text.RegularExpressions.Regex.Matches(sddl, @"\([^)]*\)").Select(m => m.Value).Order().ToArray();
            var sddl = acl.GetSecurityDescriptorSddlForm(System.Security.AccessControl.AccessControlSections.Access);
            Assert.Equal(Aces(Winget.WindowsTempSddl), Aces(sddl));               // exactly these rules (Windows keeps them in its own order)
            // like Windows' own: Users may add files (each its creator's) but not list or change the folder's other files
            var users = acl.GetAccessRules(true, false, typeof(System.Security.Principal.SecurityIdentifier)).Cast<System.Security.AccessControl.FileSystemAccessRule>()
                .Single(r => r.IdentityReference.Value == "S-1-5-32-545");
            Assert.True(users.FileSystemRights.HasFlag(System.Security.AccessControl.FileSystemRights.CreateFiles));
            Assert.False(users.FileSystemRights.HasFlag(System.Security.AccessControl.FileSystemRights.ListDirectory));
            Assert.False(users.FileSystemRights.HasFlag(System.Security.AccessControl.FileSystemRights.Delete));
            Winget.EnsureWindowsTemp(); // there: nothing to do
        }
        finally
        {
            // the creator still owns it: give the test's account the right to delete it
            var open = new System.Security.AccessControl.DirectorySecurity();
            open.SetSecurityDescriptorSddlForm("D:(A;OICI;FA;;;WD)");
            if (Directory.Exists(Winget.WindowsTemp)) new DirectoryInfo(Winget.WindowsTemp).SetAccessControl(open);
            Winget.WindowsTemp = keep;
        }
    }
}
