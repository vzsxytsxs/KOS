using System.Runtime.InteropServices;
using Microsoft.Win32;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// KOS Video remembers the volume and mute the user left when it closed, for every video (shell\video\Player.cpp: ReadVolume and
/// SaveVolume, HKEY_CURRENT_USER\Software\TheKOS\Media). Run against a key of the tests under HKEY_CURRENT_USER, never the app's own.
/// What matters: what is read back is what was left, and a value that is missing, of another type or out of range is the default
/// (full volume, not muted), never a volume past the ends.
/// </summary>
public sealed class KosVideoVolumeTests : IDisposable
{
    static readonly string Dll = Path.Combine(Path.GetDirectoryName(ImageImportTests.ImageRoot())!, "shell", "bin", "KosVideoCore.dll");

    static KosVideoVolumeTests()
    {
        Assert.True(File.Exists(Dll), $"{Dll} is missing: run shell\\build.cmd first.");
        NativeLibrary.Load(Dll);
    }

    const string D = "KosVideoCore.dll";
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosVideoReadVolume(string? key, out int muted);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosVideoSaveVolume(string? key, double volume, int muted);

    readonly string _key = @"Software\KosTests\VideoVolume-" + Guid.NewGuid().ToString("N");

    public void Dispose() => Registry.CurrentUser.DeleteSubKeyTree(_key, throwOnMissingSubKey: false);

    (int Volume, bool Muted) Read()
    {
        var volume = KosVideoReadVolume(_key, out var muted);
        return (volume, muted == 1);
    }

    void Raw(string name, object value, RegistryValueKind kind)
    {
        using var k = Registry.CurrentUser.CreateSubKey(_key);
        k.SetValue(name, value, kind);
    }

    [Fact]
    public void Nothing_saved_is_full_volume_not_muted() => Assert.Equal((100, false), Read());

    [Theory]
    [InlineData(0.35, 1, 35, true)]
    [InlineData(0.35, 0, 35, false)]
    [InlineData(0.0, 0, 0, false)]   // silence is a volume the user can leave, not "nothing saved"
    [InlineData(1.0, 1, 100, true)]
    [InlineData(0.5049, 0, 50, false)]
    [InlineData(0.505, 0, 51, false)] // whole percents, rounded
    public void What_is_saved_is_read_back(double volume, int muted, int percent, bool readMuted)
    {
        Assert.Equal(1, KosVideoSaveVolume(_key, volume, muted));
        Assert.Equal((percent, readMuted), Read());
        using var k = Registry.CurrentUser.OpenSubKey(_key)!;
        Assert.Equal(RegistryValueKind.DWord, k.GetValueKind("VideoVolume"));
        Assert.Equal(RegistryValueKind.DWord, k.GetValueKind("VideoMuted"));
    }

    [Theory]
    [InlineData(1.7, 100)]
    [InlineData(-0.2, 0)]
    [InlineData(double.NaN, 0)]
    [InlineData(double.PositiveInfinity, 100)]
    public void A_volume_past_the_ends_is_saved_at_the_nearest_end(double volume, int percent)
    {
        Assert.Equal(1, KosVideoSaveVolume(_key, volume, 0));
        using (var k = Registry.CurrentUser.OpenSubKey(_key)!) Assert.Equal(percent, (int)k.GetValue("VideoVolume")!);
        Assert.Equal((percent, false), Read());
    }

    [Theory]
    [InlineData(101)]
    [InlineData(1000)]
    [InlineData(-1)] // a DWORD: 4294967295
    public void A_volume_out_of_range_reads_as_full(int raw)
    {
        Raw("VideoVolume", raw, RegistryValueKind.DWord);
        Raw("VideoMuted", 1, RegistryValueKind.DWord);
        Assert.Equal((100, true), Read()); // the mute next to it still counts
    }

    [Fact]
    public void The_highest_volume_in_range_is_kept()
    {
        Raw("VideoVolume", 100, RegistryValueKind.DWord);
        Assert.Equal((100, false), Read());
        Raw("VideoVolume", 99, RegistryValueKind.DWord);
        Assert.Equal((99, false), Read());
    }

    [Theory]
    [InlineData(2)]
    [InlineData(-1)]
    public void A_mute_out_of_range_reads_as_not_muted(int raw)
    {
        Raw("VideoVolume", 40, RegistryValueKind.DWord);
        Raw("VideoMuted", raw, RegistryValueKind.DWord);
        Assert.Equal((40, false), Read()); // the volume next to it still counts
    }

    [Fact]
    public void Values_of_another_type_read_as_the_default()
    {
        Raw("VideoVolume", "50", RegistryValueKind.String);
        Raw("VideoMuted", "1", RegistryValueKind.String);
        Assert.Equal((100, false), Read());
        Raw("VideoVolume", 50L, RegistryValueKind.QWord);
        Raw("VideoMuted", 1L, RegistryValueKind.QWord);
        Assert.Equal((100, false), Read());
        // one of another type and one right: the right one still counts (a failed read doesn't spoil the next one)
        Raw("VideoMuted", 1, RegistryValueKind.DWord);
        Assert.Equal((100, true), Read());
        Raw("VideoVolume", 30, RegistryValueKind.DWord);
        Raw("VideoMuted", new byte[] { 1, 0, 0, 0, 0, 0, 0, 0 }, RegistryValueKind.Binary);
        Assert.Equal((30, false), Read());
        // shorter than a DWORD: a size left from that read must not cut the next one short
        Raw("VideoMuted", 1, RegistryValueKind.DWord);
        Raw("VideoVolume", new byte[] { 50 }, RegistryValueKind.Binary);
        Assert.Equal((100, true), Read());
        Raw("VideoVolume", "", RegistryValueKind.String);
        Assert.Equal((100, true), Read());
    }

    [Fact]
    public void The_tests_never_reach_the_apps_own_key()
    {
        Assert.Equal(-1, KosVideoReadVolume(null, out _));
        Assert.Equal(0, KosVideoSaveVolume(null, 0.5, 0));
        Assert.Equal(-1, KosVideoReadVolume("", out _)); // empty would be HKEY_CURRENT_USER itself
        Assert.Equal(0, KosVideoSaveVolume("", 0.5, 0));
    }

    /// <summary>
    /// The app reads it before any video opens (the player starts at it) and saves it when its window goes, also when Windows
    /// ends the session (no WM_DESTROY then). Read from the checkout.
    /// </summary>
    [Fact]
    public void The_app_reads_it_before_the_window_and_saves_it_when_it_closes()
    {
        var app = File.ReadAllText(Path.Combine(Path.GetDirectoryName(ImageImportTests.ImageRoot())!, "shell", "video", "KosVideo.cpp"));
        var main = app[app.IndexOf("int WINAPI wWinMain(", StringComparison.Ordinal)..];
        var read = main.IndexOf("const SavedVolume saved = ReadVolume();", StringComparison.Ordinal);
        Assert.InRange(read, 0, main.IndexOf("CreateWindowExW(", StringComparison.Ordinal));
        Assert.Contains("g_volume = saved.Volume;", main);
        Assert.Contains("g_muted = saved.Muted;", main);

        var destroy = app[app.IndexOf("case WM_DESTROY:", StringComparison.Ordinal)..];
        Assert.InRange(destroy.IndexOf("SaveVolume({ g_volume, g_muted });", StringComparison.Ordinal), 0, destroy.IndexOf("PostQuitMessage(0);", StringComparison.Ordinal));
        var end = app[app.IndexOf("case WM_ENDSESSION:", StringComparison.Ordinal)..];
        Assert.InRange(end.IndexOf("if (wParam) SaveVolume({ g_volume, g_muted });", StringComparison.Ordinal), 0, end.IndexOf("return 0;", StringComparison.Ordinal));
    }
}
