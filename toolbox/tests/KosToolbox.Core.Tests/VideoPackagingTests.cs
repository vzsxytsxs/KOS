using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// KOS Video is a part of KOS Setup of its own, installed by default (Program Files\KOS\video, also in the image), asks for no
/// elevation, registers itself ("Open with", the Start menu) and takes that back before its folder goes. Nothing makes it the app
/// that opens a video by default. Read from the checkout; the same checks KOS Photos' packaging has (PhotosPackagingTests).
/// </summary>
public class VideoPackagingTests
{
    static string Repo() => Path.GetFullPath(Path.Combine(ImageImportTests.ImageRoot(), ".."));
    static string Read(params string[] parts) => File.ReadAllText(Path.Combine([Repo(), .. parts]));

    [Fact]
    public void KosSetupInstallsItByDefault_RegistersIt_AndTakesThatBackBeforeTheFolderGoes()
    {
        var iss = Read("installer", "KOS-Setup.iss");
        Assert.Matches(@"(?m)^Name: ""video""; Description: ""[^""]+""; Types: default\r?$", iss); // ticked on a new install
        Assert.Contains("PartCount = 9;", iss);
        Assert.Contains("Parts[8] := 'video';", iss);
        Assert.Contains("'video': Result := 'KosVideo.exe';", iss);
        Assert.Contains("'video': Result := 'KosVideo.zip';", iss);
        Assert.Contains("(Part <> 'video');", iss); // a native program: it doesn't ask for the .NET runtime
        Assert.Contains("(Run(Video, '--register') <> 0)", iss);
        // an update from a setup that didn't have the part ticks it: every part from the recorded count on (TickNewParts)
        Assert.Contains("for I := First to PartCount - 1 do WizardForm.ComponentsList.Checked[I] := True;", iss);

        // unticked later: the app takes its entries out while its exe is still there
        var remove = iss[iss.IndexOf("procedure RemovePart(Part: String);", StringComparison.Ordinal)..];
        Assert.InRange(remove.IndexOf(@"Run(PartDir(Part) + '\KosVideo.exe', '--unregister')", StringComparison.Ordinal), 0, remove.IndexOf("DelTree(PartDir(Part)", StringComparison.Ordinal));
        // uninstalled: closed, its entries out, then its folder
        var close = iss.IndexOf("/IM KosVideo.exe", StringComparison.Ordinal);
        var unregister = iss.IndexOf(@"Exec(Kos + '\video\KosVideo.exe', '--unregister'", StringComparison.Ordinal);
        var folder = iss.IndexOf(@"DelIf(Kos + '\video');", StringComparison.Ordinal);
        Assert.True(close > 0 && close < unregister && unregister < folder, $"close {close}, unregister {unregister}, folder {folder}");
    }

    [Fact]
    public void ItIsBuiltIntoItsOwnPart_AndTheReleaseAndTheImageTakeItFromThere()
    {
        var build = Read("shell", "build.cmd");
        Assert.Contains(@"copy /y ""%OUT%\KosVideo.exe"" ""%~dp0..\video\publish\win-x64\""", build);
        Assert.Contains(@"/MANIFESTINPUT:""%~dp0video\KosVideo.manifest""", build);
        Assert.Contains(@"<requestedExecutionLevel level=""asInvoker""", Read("shell", "video", "KosVideo.manifest")); // it never asks for elevation
        Assert.Contains(@"Key = 'video'; Name = 'KOS Video'; Src = Join-Path $root 'video\publish\win-x64'; Zip = 'KosVideo.zip'", Read("installer", "build-release.ps1"));
        Assert.Contains(@"File = 'video\publish\win-x64\KosVideo.exe'", Read("scripts", "check-release-build.ps1"));
        Assert.Contains("video/publish/win-x64/", Read(".github", "workflows", "release.yml"));
        Assert.Contains("video = 'KosVideo.exe'", Read("image", "building", "kos-apps.ps1"));
        Assert.Contains("video = 'KosVideo.exe'", Read("image", "tests", "verify-iso.ps1"));
        // the app itself links no network library, and the test-only video writer is in the DLL alone
        var exe = build.Split('\n').Single(l => l.Contains(@"/Fe""%OUT%\KosVideo.exe"""));
        Assert.DoesNotContain("EditTestClip.cpp", exe);
        foreach (var library in new[] { "ws2_32", "winhttp", "wininet", "urlmon", "mfnetsrc" }) Assert.DoesNotContain(library, exe, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The option "open without administrator rights" (shell\media\Token.h; MediaTokenTests runs it) only works if the app
    /// asks first thing: after the registration's branch, which must keep its rights, and before any file is opened.</summary>
    [Fact]
    public void TheAppLeavesItsAdministratorRightsBeforeItOpensAnyFile()
    {
        var app = Read("shell", "video", "KosVideo.cpp");
        var main = app[app.IndexOf("int WINAPI wWinMain(", StringComparison.Ordinal)..];
        var register = main.IndexOf("RegisterArgument(commandLine)", StringComparison.Ordinal);
        var leave = main.IndexOf("if (KosMedia::LeaveAdmin()) return 0;", StringComparison.Ordinal);
        var open = main.IndexOf("OpenVideo(", StringComparison.Ordinal);
        Assert.True(register > 0 && register < leave && leave < open, $"register {register}, leave {leave}, open {open}");
        Assert.Contains("return ok ? 0 : 1;", main[register..leave]); // the registration returns before the option is looked at
        Assert.DoesNotContain("CreateWindowExW", main[..leave]);      // and no window exists yet: nothing can be dropped on it
    }

    /// <summary>The player is handed an open file, never a name it could resolve as an address.</summary>
    [Fact]
    public void ThePlayerIsGivenAnOpenFileNeverAnAddress()
    {
        var player = Read("shell", "video", "Player.cpp");
        Assert.Contains("MFCreateFile(MF_ACCESSMODE_READ", player);
        Assert.Contains("SetSourceFromByteStream(", player);
        Assert.DoesNotContain("SetSource(", player);
        Assert.Contains("MFSTARTUP_LITE", player); // Media Foundation without its sockets library
        var app = Read("shell", "video", "KosVideo.cpp");
        var open = app[app.IndexOf("void OpenVideo(", StringComparison.Ordinal)..];
        Assert.InRange(open.IndexOf(@"path.find(L""://"")", StringComparison.Ordinal), 0, open.IndexOf("g_player.Open(", StringComparison.Ordinal));
    }

    [Fact]
    public void NothingMakesItTheDefaultApp()
    {
        // the image's default apps don't know KOS Video
        Assert.DoesNotContain("KOS.Video", Read("data", "image", "default-app-associations.xml"), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("KosVideo", Read("data", "image", "default-app-associations.xml"), StringComparison.OrdinalIgnoreCase);
        // the app's registration writes no type's default value and no UserChoice (KosVideoRegisterTests runs it; this holds the source)
        var register = Read("shell", "video", "Register.cpp");
        Assert.DoesNotContain("UserChoice", register);
        Assert.All(System.Text.RegularExpressions.Regex.Matches(register, @"Classes \+ extension[^)]*"), m => Assert.EndsWith(@"L""\\OpenWithProgids""", m.Value));
    }
}
