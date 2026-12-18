using Microsoft.Win32;
using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>
/// KOS Photos' registration with Windows (shell\photos\Register.cpp: "Open with", Settings › Default apps, the Start menu shortcut),
/// run against a key of the tests under HKEY_CURRENT_USER and a temporary folder instead of HKEY_LOCAL_MACHINE and the Start menu.
/// What matters most: it never says which app opens a type, and taking it out leaves what other apps wrote exactly as it was.
/// </summary>
public sealed class PhotosRegisterTests : IDisposable
{
    const string Exe = @"C:\Program Files\KOS\photos\KosPhotos.exe", ProgId = "KOS.Photos.Image", Classes = @"SOFTWARE\Classes\";
    readonly string _key = @"Software\KosTests\Photos-" + Guid.NewGuid().ToString("N");
    readonly string _programs = Directory.CreateTempSubdirectory("kos-photos-").FullName;

    public void Dispose()
    {
        Registry.CurrentUser.DeleteSubKeyTree(_key, throwOnMissingSubKey: false);
        Directory.Delete(_programs, recursive: true);
    }

    bool Register() => PhotosCore.KosPhotosRegister(_key, Exe, _programs, 0) == 1;
    bool Unregister() => PhotosCore.KosPhotosRegister(_key, Exe, _programs, 1) == 1;
    string Shortcut => Path.Combine(_programs, "KOS Photos.lnk");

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

    [Fact]
    public void Registering_puts_the_app_in_Open_with_for_every_type_it_lists()
    {
        Assert.True(Register());
        var command = $"\"{Exe}\" \"%1\"";
        Assert.Equal(command, Value(Classes + ProgId + @"\shell\open\command", null));
        Assert.Equal(command, Value(Classes + @"Applications\KosPhotos.exe\shell\open\command", null));
        Assert.Equal("KOS Photos", Value(Classes + @"Applications\KosPhotos.exe", "FriendlyAppName"));
        // Settings > Apps > Default apps lists what RegisteredApplications points at
        var capabilities = Assert.IsType<string>(Value(@"SOFTWARE\RegisteredApplications", "KOS Photos"));
        Assert.Equal("KOS Photos", Value(capabilities, "ApplicationName"));

        var types = Names(Classes + @"Applications\KosPhotos.exe\SupportedTypes").Order(StringComparer.Ordinal).ToArray();
        Assert.Superset(new HashSet<string> { ".jpg", ".jpeg", ".png", ".gif", ".bmp", ".tif", ".tiff", ".webp", ".heic", ".avif" }, types.ToHashSet());
        Assert.All(types, t => Assert.Equal(1, PhotosCore.KosPhotosListed("photo" + t))); // the same list the folder's next and previous use
        Assert.Equal(types, Names(capabilities + @"\FileAssociations").Order(StringComparer.Ordinal).ToArray());
        foreach (var type in types)
        {
            Assert.Equal(ProgId, Value(capabilities + @"\FileAssociations", type));
            Assert.Contains(ProgId, Names(Classes + type + @"\OpenWithProgids"));
        }
        Assert.True(File.Exists(Shortcut));
    }

    /// <summary>
    /// A file whose app is KOS Photos shows Windows' own picture file icon where it has no thumbnail, not KOS's logo (asked after the
    /// phase's first real use). Registering again, as /publish does over an installed copy, replaces the old icon.
    /// </summary>
    [Fact]
    public void The_type_has_Windows_own_picture_icon_also_over_an_older_registration()
    {
        using (var k = Registry.CurrentUser.CreateSubKey(_key + @"\" + Classes + ProgId + @"\DefaultIcon")) k.SetValue(null, $"\"{Exe}\",0"); // the old one
        Assert.True(Register());
        Assert.Equal(@"%SystemRoot%\System32\imageres.dll,-72", Value(Classes + ProgId + @"\DefaultIcon", null));
        using var icon = Registry.CurrentUser.OpenSubKey(_key + @"\" + Classes + ProgId + @"\DefaultIcon")!;
        Assert.Equal(RegistryValueKind.ExpandString, icon.GetValueKind(null)); // %SystemRoot% is expanded where it is read
    }

    [Fact]
    public void Registering_never_says_which_app_opens_a_type()
    {
        Set(Classes + ".jpg", null, "jpegfile"); // another app is the one that opens .jpg
        Assert.True(Register());
        var (keys, _) = Dump();
        Assert.Equal("jpegfile", Value(Classes + ".jpg", null));
        Assert.Null(Value(Classes + ".png", null));          // a type's own value (its default app) is never written
        Assert.Empty(Names(Classes + ".png"));
        Assert.DoesNotContain(keys, k => k.Contains("UserChoice", StringComparison.OrdinalIgnoreCase));
        // under a type, only its "Open with" list is touched
        Assert.All(keys.Where(k => k.StartsWith(@"\SOFTWARE\Classes\.", StringComparison.Ordinal) && k.Count(c => c == '\\') > 3),
            k => Assert.EndsWith(@"\OpenWithProgids", k));
    }

    [Fact]
    public void Unregistering_leaves_what_other_apps_wrote_exactly_as_it_was()
    {
        // what a PC has before KOS Photos: another app opens .jpg and is in its "Open with", another registered app, KOS Setup's own key
        Set(Classes + ".jpg", null, "jpegfile");
        Set(Classes + @".jpg\OpenWithProgids", "Other.Viewer", "");
        Set(Classes + @"Other.Viewer\shell\open\command", null, "\"C:\\other.exe\" \"%1\"");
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
        Assert.DoesNotContain(after.Keys, k => k.Contains("Photos", StringComparison.OrdinalIgnoreCase)); // nothing of KOS Photos is left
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

    /// <summary>The whole command line, as Windows gives it. A .cmd line ending in "&gt;nul 2&gt;&amp;1" (the image's first boot) and
    /// Start-Process leave a space after the argument: compared as text, "--register " opened a window for a file of that name and
    /// the first boot waited on it.</summary>
    [Theory]
    [InlineData("\"C:/Program Files/KOS/photos/KosPhotos.exe\" --register", 1)]
    [InlineData("\"C:/Program Files/KOS/photos/KosPhotos.exe\" --register ", 1)]   // from a .cmd with redirections
    [InlineData("\"C:/Program Files/KOS/photos/KosPhotos.exe\"  --unregister  ", 2)]
    [InlineData("KosPhotos.exe \"--unregister\"", 2)]
    [InlineData("KosPhotos.exe", 0)]
    [InlineData("KosPhotos.exe \"D:/photos/--register.jpg\"", 0)]                 // a file, whatever its name
    [InlineData("KosPhotos.exe --register D:/photos/a.jpg", 0)]                   // not the verb alone: nothing is registered
    [InlineData("KosPhotos.exe --Register", 0)]
    public void The_verb_is_read_as_an_argument_so_a_trailing_space_changes_nothing(string commandLine, int verb) =>
        Assert.Equal(verb, PhotosCore.KosPhotosVerb(commandLine));
}
