using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// KOS Video is a part of KOS Setup of its own, installed by default (Program Files\KOS\video, also in the image), asks for no
/// elevation, registers itself ("Open with", the Start menu) and takes that back before its folder goes. On a new image it opens
/// video files by default; no existing choice is changed. Read from the checkout; the same checks KOS Photos' packaging has (PhotosPackagingTests).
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
        Assert.Contains("PartCount = 10;", iss);
        Assert.Contains("Parts[8] := 'video';", iss);
        Assert.Contains("'video': Result := 'KosVideo.exe';", iss);
        Assert.Contains("'video': Result := 'KosVideo.zip';", iss);
        Assert.Contains("(Part <> 'video') and", iss); // a native program: it doesn't ask for the .NET runtime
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
        Assert.InRange(open.IndexOf("if (!IsFilePath(path))", StringComparison.Ordinal), 0, open.IndexOf("g_player.Open(", StringComparison.Ordinal));
    }

    /// <summary>
    /// The metadata's removal keeps the original's name ending, and its result has no download mark (Zone.Identifier): it is done
    /// only under a video's name, so a video's bytes under a program's name (".hta") never come out unmarked. A cut is always
    /// written as .mp4 and replaces only an .mp4 or .m4v.
    /// </summary>
    [Fact]
    public void TheMetadataIsRemovedOnlyUnderAVideosName()
    {
        var app = Read("shell", "video", "KosVideo.cpp");
        var clean = app[app.IndexOf("std::wstring CleanReason()", StringComparison.Ordinal)..];
        Assert.InRange(clean.IndexOf("if (!ListedExtension(g_path)) return T::NotAVideoName();", StringComparison.Ordinal), 0, clean.IndexOf("return g_movie->Patches.empty()", StringComparison.Ordinal));
    }

    /// <summary>
    /// The test exports (writing a test video, registering under a test key, a save whose writer the test drives, the core's text
    /// dumps) are in the DLLs only: KOS Video's exe and KOS Photos' (they share shell\media) export nothing at all (security review,
    /// round 1). Read from the built files, as CI builds them before the tests (shell\build.cmd).
    /// </summary>
    [Fact]
    public void TheAppsExportNothing()
    {
        var bin = Path.Combine(Repo(), "shell", "bin");
        Assert.Empty(Exports(Path.Combine(bin, "KosVideo.exe")));
        Assert.Empty(Exports(Path.Combine(bin, "KosPhotos.exe")));
        Assert.Empty(Exports(Path.Combine(bin, "KosTasks.exe")));
        // the reader of the table works: the DLLs' are there
        Assert.Contains("KosVideoInspect", Exports(Path.Combine(bin, "KosVideoCore.dll")));
        Assert.Contains("KosVideoTestClip", Exports(Path.Combine(bin, "KosVideoCore.dll")));
        Assert.Contains("KosMediaSave", Exports(Path.Combine(bin, "KosMediaCore.dll")));
        Assert.Contains("KosMediaLeaveAdmin", Exports(Path.Combine(bin, "KosMediaCore.dll")));
        Assert.Contains("KosPhotosVerb", Exports(Path.Combine(bin, "KosPhotosCore.dll")));
    }

    /// <summary>The names in a PE file's export table.</summary>
    static List<string> Exports(string file)
    {
        using var pe = new System.Reflection.PortableExecutable.PEReader(File.OpenRead(file), System.Reflection.PortableExecutable.PEStreamOptions.PrefetchEntireImage);
        var names = new List<string>();
        var directory = pe.PEHeaders.PEHeader!.ExportTableDirectory;
        if (directory.Size == 0) return names;
        var table = pe.GetSectionData(directory.RelativeVirtualAddress).GetReader();
        table.Offset = 24; // IMAGE_EXPORT_DIRECTORY: NumberOfNames, then (at 32) AddressOfNames
        var count = table.ReadInt32();
        table.Offset = 32;
        var list = pe.GetSectionData(table.ReadInt32()).GetReader();
        for (var i = 0; i < count; i++)
        {
            var name = pe.GetSectionData(list.ReadInt32()).GetReader();
            names.Add(name.ReadUTF8(name.IndexOf(0)));
        }
        return names;
    }

    [Fact]
    public void OnANewImageItOpensTheVideoTypesItRegisters_AndItsProgIdIsThereBeforeTheFirstSignIn()
    {
        var register = Read("shell", "video", "Register.cpp");
        var types = System.Text.RegularExpressions.Regex.Matches(System.Text.RegularExpressions.Regex.Match(register, @"list\{ (.*?) \};").Groups[1].Value, "L\"(\\.\\w+)\"")
            .Select(m => m.Groups[1].Value).Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(14, types.Length);
        var xml = System.Xml.Linq.XDocument.Parse(Read("data", "image", "default-app-associations.xml"));
        var video = xml.Root!.Elements("Association").Where(e => (string?)e.Attribute("ProgId") == "KOS.Video.File")
            .Select(e => (string)e.Attribute("Identifier")!).Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(types, video);
        // the build writes the ProgId's command into the image, as the app itself writes it
        var step = Read("image", "building", "steps", "install", "14-kos-apps.ps1");
        Assert.Contains("""'"C:\Program Files\KOS\video\KosVideo.exe" "%1"'""", step);
        Assert.Contains(@"Classes\KOS.Video.File\shell\open\command", step);
        Assert.Contains("Edit-ImageRegistry $Mount 'SOFTWARE'", step);
        Assert.Contains("KOS.Video.File", Read("image", "tests", "verify-iso.ps1"));
    }

    [Theory]
    [InlineData("NVIDIA Profile Inspector", @"C:\ProgramData\TheKOS\tools\nvidiaProfileInspector\nvidiaProfileInspector.exe")]
    [InlineData("Radeon Software Slimmer", @"C:\ProgramData\TheKOS\tools\RadeonSoftwareSlimmer\RadeonSoftwareSlimmer.exe")]
    public void TheToolsTheImageCarriesHaveAStartMenuShortcut(string name, string target)
    {
        var folder = Path.Combine(Repo(), "image", "src", "ProgramData", "Microsoft", "Windows", "Start Menu", "Programs", "Tools");
        var link = File.ReadAllBytes(Path.Combine(folder, name + ".lnk"));
        Assert.Contains(target, System.Text.Encoding.Latin1.GetString(link) + System.Text.Encoding.Unicode.GetString(link), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(2, Directory.GetFiles(folder, "*.lnk").Length); // one each, no second link under the program's file name
    }

    [Fact]
    public void ItWritesNoUsersChoiceAnywhere()
    {
        // the app's registration writes no type's default value and no UserChoice (KosVideoRegisterTests runs it; this holds the source)
        var register = Read("shell", "video", "Register.cpp");
        Assert.DoesNotContain("UserChoice", register);
        Assert.All(System.Text.RegularExpressions.Regex.Matches(register, @"Classes \+ extension[^)]*"), m => Assert.EndsWith(@"L""\\OpenWithProgids""", m.Value));
    }
}
