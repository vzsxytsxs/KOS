using System.Runtime.InteropServices;
using Microsoft.Win32;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// KOS Video's registration with Windows (shell\video\Register.cpp: "Open with", Settings › Default apps, the Start menu shortcut),
/// run against a key of the tests under HKEY_CURRENT_USER and a temporary folder instead of HKEY_LOCAL_MACHINE and the Start menu.
/// What matters most: it never says which app opens a type, and taking it out leaves what other apps wrote exactly as it was.
/// The same checks KOS Photos' registration has (PhotosRegisterTests): the two follow one pattern.
/// </summary>
public sealed class KosVideoRegisterTests : IDisposable
{
    static readonly string Dll = Path.Combine(Path.GetDirectoryName(ImageImportTests.ImageRoot())!, "shell", "bin", "KosVideoCore.dll");

    static KosVideoRegisterTests()
    {
        Assert.True(File.Exists(Dll), $"{Dll} is missing: run shell\\build.cmd first.");
        NativeLibrary.Load(Dll); // the DllImports below find it by name once it's loaded
    }

    const string D = "KosVideoCore.dll";
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosVideoRegister(string testKey, string exe, string programs, int remove);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosVideoListed(string name);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosVideoRegisterArgument(string? commandLine);

    const string Exe = @"C:\Program Files\KOS\video\KosVideo.exe", ProgId = "KOS.Video.File", Classes = @"SOFTWARE\Classes\";
    readonly string _key = @"Software\KosTests\Video-" + Guid.NewGuid().ToString("N");
    readonly string _programs = Directory.CreateTempSubdirectory("kos-video-").FullName;

    public void Dispose()
    {
        Registry.CurrentUser.DeleteSubKeyTree(_key, throwOnMissingSubKey: false);
        Directory.Delete(_programs, recursive: true);
    }

    bool Register() => KosVideoRegister(_key, Exe, _programs, 0) == 1;
    bool Unregister() => KosVideoRegister(_key, Exe, _programs, 1) == 1;
    string Shortcut => Path.Combine(_programs, "KOS Video.lnk");

    object? Value(string key, string? name)
    {
        using var k = Registry.CurrentUser.OpenSubKey(_key + @"\" + key);
        return k?.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
    }

    string[] Names(string key)
    {
        using var k = Registry.CurrentUser.OpenSubKey(_key + @"\" + key);
        return k?.GetValueNames() ?? [];
    }

    void Set(string key, string? name, string value)
    {
        using var k = Registry.CurrentUser.CreateSubKey(_key + @"\" + key);
        k.SetValue(name, value);
    }

    /// <summary>Every key under the tests' key, and every value with its kind and data.</summary>
    (List<string> Keys, List<string> Values) Dump()
    {
        var keys = new List<string>();
        var values = new List<string>();
        void Walk(RegistryKey key, string path)
        {
            keys.Add(path);
            foreach (var name in key.GetValueNames())
            {
                var data = key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                values.Add($@"{path}\[{name}] {key.GetValueKind(name)} {(data is byte[] b ? Convert.ToHexString(b) : data)}");
            }
            foreach (var sub in key.GetSubKeyNames()) { using var child = key.OpenSubKey(sub)!; Walk(child, path + @"\" + sub); }
        }
        using (var root = Registry.CurrentUser.CreateSubKey(_key)) Walk(root, "");
        keys.Sort(StringComparer.Ordinal);
        values.Sort(StringComparer.Ordinal);
        return (keys, values);
    }

    /// <summary>
    /// What the app's command line asks of the registration. A script's line with a redirection ("KosVideo.exe --register &gt;nul",
    /// as the first boot has it) reaches the app with the space before the redirection: compared exactly, the app took
    /// "--register " for a file, opened its window and the script waited for it (found in real use, 2026-12-15).
    /// An option it doesn't know is an error, never a file.
    /// </summary>
    [Theory]
    [InlineData("--register", 1)]
    [InlineData("--register ", 1)]
    [InlineData("  --register \t", 1)]
    [InlineData("--unregister", 2)]
    [InlineData(" --unregister  ", 2)]
    [InlineData("--registers", -1)]
    [InlineData("--register C:\\a.mp4", -1)]
    [InlineData("--nothing ", -1)]
    [InlineData("-", 0)]
    [InlineData("\"C:\\videos\\--register\"", 0)]
    [InlineData("\"C:\\videos\\a.mp4\"", 0)]
    [InlineData("", 0)]
    [InlineData("   ", 0)]
    [InlineData(null, 0)]
    public void The_command_line_asks_for_the_registration_whatever_spaces_a_script_leaves_around_it(string? commandLine, int asked)
        => Assert.Equal(asked, KosVideoRegisterArgument(commandLine));

    [Fact]
    public void Registering_puts_the_app_in_Open_with_for_every_type_it_lists()
    {
        Assert.True(Register());
        var command = $"\"{Exe}\" \"%1\"";
        Assert.Equal(command, Value(Classes + ProgId + @"\shell\open\command", null));
        Assert.Equal(command, Value(Classes + @"Applications\KosVideo.exe\shell\open\command", null));
        Assert.Equal("KOS Video", Value(Classes + @"Applications\KosVideo.exe", "FriendlyAppName"));
        // Settings > Apps > Default apps lists what RegisteredApplications points at
        var capabilities = Assert.IsType<string>(Value(@"SOFTWARE\RegisteredApplications", "KOS Video"));
        Assert.Equal("KOS Video", Value(capabilities, "ApplicationName"));

        var types = Names(Classes + @"Applications\KosVideo.exe\SupportedTypes").Order(StringComparer.Ordinal).ToArray();
        Assert.Superset(new HashSet<string> { ".mp4", ".m4v", ".mov", ".3gp", ".mkv", ".webm", ".avi", ".wmv", ".ts", ".mpg" }, types.ToHashSet());
        Assert.DoesNotContain(".flv", types); // Windows has no reader for it: the app must not offer to open it
        Assert.All(types, t => Assert.Equal(1, KosVideoListed("video" + t))); // the same list the folder's next and previous use
        Assert.Equal(types, Names(capabilities + @"\FileAssociations").Order(StringComparer.Ordinal).ToArray());
        foreach (var type in types)
        {
            Assert.Equal(ProgId, Value(capabilities + @"\FileAssociations", type));
            Assert.Contains(ProgId, Names(Classes + type + @"\OpenWithProgids"));
        }
        Assert.True(File.Exists(Shortcut));
    }

    [Fact]
    public void The_folder_lists_videos_by_their_extension_whatever_its_case()
    {
        Assert.Equal(1, KosVideoListed(@"C:\clips\A.MP4"));
        Assert.Equal(1, KosVideoListed("a.b.MkV"));
        Assert.Equal(0, KosVideoListed("a.flv"));
        Assert.Equal(0, KosVideoListed("a.mp4.txt"));
        Assert.Equal(0, KosVideoListed("mp4"));
        Assert.Equal(0, KosVideoListed(@"C:\clips.mp4\readme"));
        Assert.Equal(0, KosVideoListed(""));
    }

    /// <summary>
    /// A file whose app is KOS Video shows Windows' own video file icon where it has no thumbnail, not KOS's logo (asked after the
    /// phase's first real use). Registering again, as /publish does over an installed copy, replaces the old icon.
    /// </summary>
    [Fact]
    public void The_type_has_Windows_own_video_icon_also_over_an_older_registration()
    {
        using (var k = Registry.CurrentUser.CreateSubKey(_key + @"\" + Classes + ProgId + @"\DefaultIcon")) k.SetValue(null, $"\"{Exe}\",0"); // the old one
        Assert.True(Register());
        Assert.Equal(@"%SystemRoot%\System32\imageres.dll,-23", Value(Classes + ProgId + @"\DefaultIcon", null));
        using var icon = Registry.CurrentUser.OpenSubKey(_key + @"\" + Classes + ProgId + @"\DefaultIcon")!;
        Assert.Equal(RegistryValueKind.ExpandString, icon.GetValueKind(null)); // %SystemRoot% is expanded where it is read
    }

    [Fact]
    public void Registering_never_says_which_app_opens_a_type()
    {
        Set(Classes + ".mp4", null, "WMP11.AssocFile.MP4"); // another app is the one that opens .mp4
        Assert.True(Register());
        var (keys, _) = Dump();
        Assert.Equal("WMP11.AssocFile.MP4", Value(Classes + ".mp4", null));
        Assert.Null(Value(Classes + ".mkv", null));          // a type's own value (its default app) is never written
        Assert.Empty(Names(Classes + ".mkv"));
        Assert.DoesNotContain(keys, k => k.Contains("UserChoice", StringComparison.OrdinalIgnoreCase));
        // under a type, only its "Open with" list is touched
        Assert.All(keys.Where(k => k.StartsWith(@"\SOFTWARE\Classes\.", StringComparison.Ordinal) && k.Count(c => c == '\\') > 3),
            k => Assert.EndsWith(@"\OpenWithProgids", k));
    }

    [Fact]
    public void Unregistering_leaves_what_other_apps_wrote_exactly_as_it_was()
    {
        // what a PC has before KOS Video: another app opens .mp4 and is in its "Open with", another registered app, KOS Setup's own key
        Set(Classes + ".mp4", null, "WMP11.AssocFile.MP4");
        Set(Classes + @".mp4\OpenWithProgids", "Other.Player", "");
        Set(Classes + @"Other.Player\shell\open\command", null, "\"C:\\other.exe\" \"%1\"");
        Set(Classes + @"Applications\other.exe", "FriendlyAppName", "Other");
        Set(@"SOFTWARE\RegisteredApplications", "Other", @"SOFTWARE\Other\Capabilities");
        Set(@"SOFTWARE\KOS\Installer", "toolbox", "an id");
        var other = Path.Combine(_programs, "Other.lnk");
        File.WriteAllText(other, "another app's shortcut");
        var before = Dump();

        Assert.True(Register());
        Assert.NotEqual(before.Values, Dump().Values);
        Assert.True(Unregister());

        var after = Dump();
        Assert.Equal(before.Values, after.Values);                       // every value that was there, and no other
        Assert.Empty(before.Keys.Except(after.Keys));                    // no key of another app is gone
        Assert.DoesNotContain(after.Keys, k => k.Contains("Video", StringComparison.OrdinalIgnoreCase)); // nothing of KOS Video is left
        Assert.False(File.Exists(Shortcut));
        Assert.True(File.Exists(other));
    }

    [Fact]
    public void Registering_twice_and_unregistering_what_was_never_registered_both_work()
    {
        Assert.True(Unregister());
        Assert.True(Register());
        var once = Dump();
        Assert.True(Register());
        Assert.Equal(once.Values, Dump().Values);
        Assert.True(Unregister());
        Assert.Empty(Dump().Values);
    }

    [Fact]
    public void A_shortcut_that_cannot_be_written_is_a_failure_not_a_silent_success()
    {
        Directory.Delete(_programs, recursive: true); // the folder isn't there: the shortcut has nowhere to go
        try { Assert.False(Register()); }
        finally { Directory.CreateDirectory(_programs); }
    }
}
