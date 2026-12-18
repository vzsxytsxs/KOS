using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// KOS Setup and superUser (installer\KOS-Setup.iss, read from the checkout): it puts the manifest's superUser64.exe in the Windows folder with its SHA-256
/// checked before and after (replacing any other file of that name), deletes an older install's PowerRun.exe only when it is exactly the PowerRun 1.6.0.0 KOS put
/// there and no refreshed KOS script still names it, gives Windows' Start menu back
/// through superUser /ws without a waiting loop, and the uninstall removes only the superUser it added. The VM round runs it for real.
/// </summary>
public class InstallerSuperUserTests
{
    static string Repo() => Path.GetFullPath(Path.Combine(ImageImportTests.ImageRoot(), ".."));

    static int At(string body, string text)
    {
        var i = body.IndexOf(text, StringComparison.Ordinal);
        Assert.True(i >= 0, text);
        return i;
    }

    static string Const(string name) => Regex.Match(IssPowershell.Iss(), @"^\s+" + name + @" = '([0-9A-F]{64})';", RegexOptions.Multiline).Groups[1].Value;

    [Fact]
    public void SetupCarriesTheManifestsSuperUser_AndChecksItsHashBeforeAndAfterPlacingIt()
    {
        var entry = JsonNode.Parse(File.ReadAllText(Path.Combine(Repo(), "manifests", "dependencies.json")))!["dependencies"]!.AsArray().Single(d => (string?)d!["id"] == "superuser")!;
        var file = entry["files"]!.AsArray().Single()!;
        Assert.Equal("src/Windows/superUser64.exe", (string?)file["path"]);
        Assert.Equal(((string)file["sha256"]!).ToUpperInvariant(), Const("SuperUserSha256"));
        var iss = IssPowershell.Iss();
        Assert.Contains("\nSource: \"..\\image\\src\\Windows\\superUser64.exe\"; DestDir: \"{tmp}\"; Flags: dontcopy\n", iss);
        // Its license (Apache 2.0) goes with it, the image's own copy.
        Assert.Contains("\nSource: \"..\\image\\src\\ProgramData\\TheKOS\\licenses\\superUser-LICENSE.txt\"; DestDir: \"{app}\\licenses\"; Flags: ignoreversion\n", iss);
        Assert.True(File.Exists(Path.Combine(Repo(), "image", "src", "ProgramData", "TheKOS", "licenses", "superUser-LICENSE.txt")));

        var body = IssPowershell.Procedure("InstallSuperUser");
        // The pinned file is already there: nothing to do. Any other superUser64.exe is replaced (deleted first, then a copy that never overwrites),
        // and the flag the uninstall reads only when there was none.
        var order = new[]
        {
            "if Have = SuperUserSha256 then Exit;",
            "ExtractTemporaryFile('superUser64.exe');",
            "if Uppercase(GetSHA256OfFile(Tmp)) <> SuperUserSha256 then RaiseException(",
            "if (Have <> '') and not DeleteFile(Target) then RaiseException(",
            "if not CopyFile(Tmp, Target, True) then RaiseException(",
            "Written := True;",
            "if Uppercase(GetSHA256OfFile(Target)) <> SuperUserSha256 then RaiseException(",
            "'\"' + Target + '\" /setowner *S-1-5-32-544 /L') <> 0 then RaiseException(",
            "if Have = '' then begin\n      RegWriteDWordValue(HKLM64, InstallerKey, 'SuperUser', 1);",
            "end else Log(Target + ' (SHA-256 ' + Have + ') replaced by superUser 6.2.');",
            "if Written and not DeleteFile(Target) then", // a half-done copy is taken back
        }.Select(t => At(body, t)).ToList();
        Assert.Equal(order.Order(), order);
        Assert.Single(Regex.Matches(body, "'SuperUser', 1"));
        Assert.Single(Regex.Matches(body, @"CopyFile\("));
        Assert.Contains("Target := ExpandConstant('{win}\\superUser64.exe');", body);

        // First thing InstallParts does: giving Windows' Start menu back (and everything after) needs it.
        var parts = IssPowershell.Procedure("InstallParts");
        Assert.True(At(parts, "InstallSuperUser;") < At(parts, "RestoreWindowsStart"));
    }

    [Fact]
    public void SetupDeletesPowerRunOnlyWhenItIsExactlyThePowerRun16KosPutThere()
    {
        // The SHA-256 of PowerRun.exe 1.6.0.0 as manifests\dependencies.json pinned it until 2026-12-18 (783016 bytes).
        Assert.Equal("4C82FBAFEF9BAB484A2FBE23E4EC8AAC06E8E296D6C9E496F4A589F97FD4AB71", Const("PowerRun16Sha256"));
        var body = IssPowershell.Procedure("RemoveOldPowerRun");
        // Each check before the one delete: superUser 6.2 in place, exactly 1.6's SHA-256, no KOS script under bin or Setup naming PowerRun.
        var delete = At(body, "else if DeleteFile(PowerRun) then");
        var checks = new[]
        {
            "PowerRun := ExpandConstant('{win}\\PowerRun.exe');\n  if not FileExists(PowerRun) then begin\n    RemovePowerRunShortcuts;\n    Exit;",
            "if not FileExists(SuperUser) or (Uppercase(GetSHA256OfFile(SuperUser)) <> SuperUserSha256) then begin\n    Log(PowerRun + ' stays: superUser 6.2 isn''t in place.');\n    Exit;",
            "Have := Uppercase(GetSHA256OfFile(PowerRun));\n  if Have <> PowerRun16Sha256 then begin\n    Log(",
            "Still := ScriptNamingPowerRun(ExpandConstant('{commonappdata}\\TheKOS\\bin'));\n  if Still = '' then Still := ScriptNamingPowerRun(ExpandConstant('{commonappdata}\\TheKOS\\Setup'));",
            "if Still <> '' then Log(",
        }.Select(t => At(body, t)).ToList();
        Assert.Equal(checks.Order(), checks);
        Assert.True(checks[^1] < delete);
        Assert.Single(Regex.Matches(body, @"DeleteFile\("));
        // Its two shortcuts from older images go only once PowerRun.exe is gone (absent, or just deleted), never while it stays.
        Assert.Contains("else if DeleteFile(PowerRun) then begin\n    Log(PowerRun + ' (PowerRun 1.6.0.0, which superUser replaced) deleted.');\n    RemovePowerRunShortcuts;\n  end else", body);
        Assert.Equal(2, Regex.Matches(body, @"RemovePowerRunShortcuts;").Count);
        var shortcuts = IssPowershell.Procedure("RemovePowerRunShortcuts");
        Assert.Equal(new[] { @"{commonprograms}\Tools\PowerRun.exe.lnk", @"{commonappdata}\TheKOS\Setup\3-Support\Services\PowerRun.exe.lnk" },
            Regex.Matches(shortcuts, @"RemovePowerRunShortcut\(ExpandConstant\('([^']+)'\)\);").Select(m => m.Groups[1].Value));
        Assert.Contains("if FileExists(Lnk) then\n    if DeleteFile(Lnk) then", IssPowershell.Procedure("RemovePowerRunShortcut"));

        // The scan: .cmd/.bat/.ps1/.vbs that name it, never through a link.
        var scan = IssPowershell.Procedure("ScriptNamingPowerRun");
        Assert.Contains("if Find.Attributes and FILE_ATTRIBUTE_REPARSE_POINT = 0 then Result := ScriptNamingPowerRun(Path);", scan);
        Assert.Contains("((Ext = '.cmd') or (Ext = '.bat') or (Ext = '.ps1') or (Ext = '.vbs')) and LoadStringFromFile(Path, Text) and (Pos('powerrun', Lowercase(String(Text))) > 0)", scan);

        // After the scripts are refreshed (an abort before leaves it), and only then.
        var parts = IssPowershell.Procedure("InstallParts");
        Assert.True(At(parts, "RefreshPinnedScripts;") < At(parts, "RemoveOldPowerRun;"));
        Assert.True(At(parts, "InstallSuperUser;") < At(parts, "RemoveOldPowerRun;"));
        // Nothing else in the setup deletes it.
        var iss = IssPowershell.Iss();
        Assert.Single(Regex.Matches(iss, @"(?i)DeleteFile\([^)]*PowerRun"));
        Assert.Single(Regex.Matches(iss, @"^\s+RemoveOldPowerRun;", RegexOptions.Multiline)); // one call
        Assert.DoesNotMatch(new Regex(@"(?i)(DelTree|DelIf|del )[^\n]*PowerRun"), iss);
    }

    [Fact]
    public void UninstallRemovesOnlyTheSuperUserSetupAdded_NeverOnAKosWindowsInstall()
    {
        var body = IssPowershell.Procedure("RemoveOwnSuperUser");
        var delete = At(body, "else if not DeleteFile(Target) then");
        Assert.Single(Regex.Matches(body, @"DeleteFile\("));
        Assert.True(At(body, "if not (RegQueryDWordValue(HKLM64, InstallerKey, 'SuperUser', Own) and (Own = 1)) or not FileExists(Target) then Exit;") < delete);
        Assert.True(At(body, "if RegValueExists(HKLM64, 'SOFTWARE\\TheKOS', 'Profile') or DirExists(ExpandConstant('{commonappdata}\\TheKOS\\bin')) then") < delete);
        Assert.True(At(body, "else if Uppercase(GetSHA256OfFile(Target)) <> SuperUserSha256 then") < delete);
        // Before the key that holds the flag goes.
        var uninstall = IssPowershell.Procedure("CurUninstallStepChanged");
        Assert.True(At(uninstall, "RemoveOwnSuperUser;") < At(uninstall, "RegDeleteKeyIncludingSubkeys(HKLM64, 'SOFTWARE\\KOS');"));
    }

    [Fact]
    public void WindowsStartIsRenamedBackThroughSuperUserWs_AndReadBackOnce()
    {
        var body = IssPowershell.Procedure("RestoreWindowsStart");
        Assert.Contains("SuperUser := ExpandConstant('{win}\\superUser64.exe');", body);
        Assert.Contains("Exec(SuperUser, '/ws \"' + ExpandConstant('{sys}\\WindowsPowerShell\\v1.0\\powershell.exe') + '\" -NoProfile ", body);
        Assert.Contains("'', SW_HIDE, ewWaitUntilTerminated, Code)", body);
        // superUser waits for the rename: no loop, no sleep, no PowerRun.
        Assert.DoesNotMatch(new Regex(@"(?i)\bfor \w+ :=|\bwhile\b[^\n]*\bdo\b|\brepeat\b|Sleep\(|PowerRun"), body);
        Assert.Single(Regex.Matches(body, @"if FileExists\(Smeh \+ '\.exe'\) then begin"));
    }
}
