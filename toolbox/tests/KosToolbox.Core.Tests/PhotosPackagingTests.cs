using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// KOS Photos is a part of KOS Setup of its own, installed by default (Program Files\KOS\photos, also in the image), asks for no
/// elevation, registers itself ("Open with", the Start menu) and takes that back before its folder goes. Nothing makes it the app
/// that opens a picture by default. Read from the checkout.
/// </summary>
public class PhotosPackagingTests
{
    static string Repo() => Path.GetFullPath(Path.Combine(ImageImportTests.ImageRoot(), ".."));
    static string Read(params string[] parts) => File.ReadAllText(Path.Combine([Repo(), .. parts]));

    [Fact]
    public void KosSetupInstallsItByDefault_RegistersIt_AndTakesThatBackBeforeTheFolderGoes()
    {
        var iss = Read("installer", "KOS-Setup.iss");
        Assert.Matches(@"(?m)^Name: ""photos""; Description: ""[^""]+""; Types: default\r?$", iss); // ticked on a new install
        Assert.Contains("PartCount = 10;", iss); // KOS Tasks is the tenth
        Assert.Contains("Parts[7] := 'photos';", iss);
        Assert.Contains("'photos': Result := 'KosPhotos.exe';", iss);
        Assert.Contains("'photos': Result := 'KosPhotos.zip';", iss);
        Assert.Contains("Result := IsApp(Part) and (Part <> 'photos') and (Part <> 'video') and (Part <> 'tasks');", iss); // a native program: it doesn't ask for the .NET runtime
        Assert.Contains("if WizardIsComponentSelected(Part) and NeedsRuntime(Part) and not RuntimeInstalled then NeedRuntime := True;", iss);
        // an update from a setup that didn't have the part ticks it, and this setup records how many parts it has
        Assert.Contains("if not RegQueryDWordValue(HKLM64, InstallerKey, 'Parts', Known) then Known := 7;", iss);
        Assert.Contains("RegWriteDWordValue(HKLM64, InstallerKey, 'Parts', PartCount);", iss);
        Assert.Contains("(Run(Photos, '--register') <> 0)", iss);

        // unticked later: the app takes its entries out while its exe is still there
        var remove = iss[iss.IndexOf("procedure RemovePart(Part: String);", StringComparison.Ordinal)..];
        Assert.InRange(remove.IndexOf(@"Run(PartDir(Part) + '\KosPhotos.exe', '--unregister')", StringComparison.Ordinal), 0, remove.IndexOf("DelTree(PartDir(Part)", StringComparison.Ordinal));
        // uninstalled: closed, its entries out, then its folder
        var close = iss.IndexOf("/IM KosPhotos.exe", StringComparison.Ordinal);
        var unregister = iss.IndexOf(@"Exec(Kos + '\photos\KosPhotos.exe', '--unregister'", StringComparison.Ordinal);
        var folder = iss.IndexOf(@"DelIf(Kos + '\photos');", StringComparison.Ordinal);
        Assert.True(close > 0 && close < unregister && unregister < folder, $"close {close}, unregister {unregister}, folder {folder}");
    }

    [Fact]
    public void ItIsBuiltIntoItsOwnPart_AndTheReleaseAndTheImageTakeItFromThere()
    {
        var build = Read("shell", "build.cmd");
        Assert.Contains(@"copy /y ""%OUT%\KosPhotos.exe"" ""%~dp0..\photos\publish\win-x64\""", build);
        Assert.Contains(@"/MANIFESTINPUT:""%~dp0photos\KosPhotos.manifest""", build);
        Assert.Contains(@"<requestedExecutionLevel level=""asInvoker""", Read("shell", "photos", "KosPhotos.manifest")); // it never asks for elevation
        Assert.Contains(@"Key = 'photos'; Name = 'KOS Photos'; Src = Join-Path $root 'photos\publish\win-x64'; Zip = 'KosPhotos.zip'", Read("installer", "build-release.ps1"));
        Assert.Contains(@"File = 'photos\publish\win-x64\KosPhotos.exe'", Read("scripts", "check-release-build.ps1"));
        Assert.Contains("photos/publish/win-x64/", Read(".github", "workflows", "release.yml"));
        Assert.Contains("photos = 'KosPhotos.exe'", Read("image", "building", "kos-apps.ps1"));
        Assert.Contains("photos = 'KosPhotos.exe'", Read("image", "tests", "verify-iso.ps1"));
    }

    /// <summary>The option "open without administrator rights" (shell\media\Token.h; MediaTokenTests runs it) only works if the app
    /// asks first thing: after the registration's branch, which must keep its rights, and before any file is opened.</summary>
    [Fact]
    public void TheAppLeavesItsAdministratorRightsBeforeItOpensAnyFile()
    {
        var app = Read("shell", "photos", "KosPhotos.cpp");
        var main = app[app.IndexOf("int WINAPI wWinMain(", StringComparison.Ordinal)..];
        var register = main.IndexOf("if (const int verb = KosPhotos::Verb(GetCommandLineW()))", StringComparison.Ordinal);
        var leave = main.IndexOf("if (KosMedia::LeaveAdmin()) return 0;", StringComparison.Ordinal);
        var open = main.IndexOf("OpenFile(", StringComparison.Ordinal);
        Assert.True(register > 0 && register < leave && leave < open, $"register {register}, leave {leave}, open {open}");
        Assert.Contains("return ok ? 0 : 1;", main[register..leave]); // the registration returns before the option is looked at
        Assert.DoesNotContain("CreateWindowExW", main[..leave]);      // and no window exists yet: nothing can be dropped on it
    }

    /// <summary>Found using the app with the monitor off (a remote session): a Direct2D target that presents to the window by itself
    /// shows nothing while Windows calls the window occluded, and the window stayed blank. It draws through the window's DC, as KOS
    /// Start and the bar do.</summary>
    [Fact]
    public void TheWindowDrawsThroughItsDc_SoItShowsWithTheMonitorOff()
    {
        var app = Read("shell", "photos", "KosPhotos.cpp");
        Assert.Contains("CreateDCRenderTarget(", app);
        Assert.Contains("BindDC(dc, &all)", app);
        Assert.DoesNotContain("CreateHwndRenderTarget(", app);
    }

    /// <summary>"Remove all metadata" writes a file with the original's name ending and no download mark (Zone.Identifier). A
    /// picture's bytes under a program's name must not come out as a program Windows no longer warns about: such a file is refused
    /// before anything is written (ListedExtension itself is run by the core's tests).</summary>
    [Fact]
    public void RemovingMetadataRefusesAFileWhoseNameIsNotAPictures_BeforeItWritesAnything()
    {
        var app = Read("shell", "photos", "KosPhotos.cpp");
        var strip = app[app.IndexOf("void StripMetadata(bool replace)", StringComparison.Ordinal)..];
        var refuse = strip.IndexOf("if (!ListedExtension(g_shown.Path)) { Notice(T::StripNotAPictureName(), true); return; }", StringComparison.Ordinal);
        Assert.InRange(refuse, 0, strip.IndexOf("KosMedia::WriteNew(", StringComparison.Ordinal));
        // saving a drawing in the original's format keeps the name ending too (a BMP's pixels are stored as they are)
        var save = app[app.IndexOf("void SaveDrawing(bool replace)", StringComparison.Ordinal)..];
        Assert.InRange(save.IndexOf("if (same && !ListedExtension(g_shown.Path)) { Notice(T::StripNotAPictureName(), true); return; }", StringComparison.Ordinal), 0, save.IndexOf("Encode(", StringComparison.Ordinal));
    }

    [Fact]
    public void NothingMakesItTheDefaultApp()
    {
        // the image's default apps and the script that sets Windows Photo Viewer's don't know KOS Photos
        foreach (var file in new[] { Path.Combine("data", "image", "default-app-associations.xml") })
            Assert.DoesNotContain("Photos.Image", Read(file), StringComparison.OrdinalIgnoreCase);
        foreach (var file in Directory.EnumerateFiles(Path.Combine(Repo(), "image"), "PhotoViewer-SetDefaults.ps1", SearchOption.AllDirectories))
            Assert.DoesNotContain("KosPhotos", File.ReadAllText(file), StringComparison.OrdinalIgnoreCase);
        // the app's registration writes no type's default value and no UserChoice (PhotosRegisterTests runs it; this holds the source)
        var register = Read("shell", "photos", "Register.cpp");
        Assert.DoesNotContain("UserChoice", register);
        Assert.All(System.Text.RegularExpressions.Regex.Matches(register, @"Classes \+ extension[^)]*"), m => Assert.EndsWith(@"L""\\OpenWithProgids""", m.Value));
    }
}
