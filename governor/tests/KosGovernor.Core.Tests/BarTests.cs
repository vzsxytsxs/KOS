using System.Buffers.Binary;
using System.Runtime.InteropServices;
using Xunit;

namespace KosGovernor.Core.Tests;

/// <summary>
/// KOS Bar (phase 19 item 11): the engine's block (<see cref="BarChannel"/>) read back by KosBar's own parser, the parser refusing
/// anything off, the widget's placement and settings (shell\bar\BarCore.cpp through shell\bin\KosBarCore.dll, built by
/// shell\build.cmd; a missing DLL fails, it is never skipped), and the section only SYSTEM and administrators may open.
/// </summary>
public sealed class BarTests
{
    static readonly string Dll = FindDll();

    static string FindDll([System.Runtime.CompilerServices.CallerFilePath] string self = "")
    {
        foreach (var start in new[] { AppContext.BaseDirectory, Path.GetDirectoryName(self) ?? "" })
            for (var dir = start.Length == 0 ? null : new DirectoryInfo(start); dir is not null; dir = dir.Parent)
                if (File.Exists(Path.Combine(dir.FullName, "shell", "bar", "BarCore.cpp"))) return Path.Combine(dir.FullName, "shell", "bin", "KosBarCore.dll");
        throw new Xunit.Sdk.XunitException("shell\\ was not found above " + AppContext.BaseDirectory + " or " + self);
    }

    static BarTests()
    {
        Assert.True(File.Exists(Dll), $"{Dll} is missing: run shell\\build.cmd first.");
        NativeLibrary.Load(Dll);
    }

    const string D = "KosBarCore.dll";
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosBarParse(byte[] data, int length, char[] output, int outLength);
    [DllImport(D)] static extern int KosBarPlaceX(int[] bar, int[] tray, int[] tasks, int[] taken, int takenCount, int width, int where, int centred, int gap);
    [DllImport(D)] static extern void KosBarSettings(long parts, long allMonitors, long where, long backdrop, int[] output);
    [DllImport(D, CharSet = CharSet.Unicode)] static extern int KosBarPackagedAppId(string? id);

    static (bool Ok, string Text) Parse(byte[] block, int? length = null)
    {
        var output = new char[4096];
        var ok = KosBarParse(block, length ?? block.Length, output, output.Length) == 1;
        return (ok, new string(output, 0, Array.IndexOf(output, '\0')));
    }

    static readonly BarChannel.Battery Viper = new(0x1532_00A6, 72, true, false, false, TrayGlyph.Mouse, 15, "Viper Ultimate");
    static readonly BarChannel.Battery Headset = new(0x1038_12AD, 9, false, false, true, TrayGlyph.Headset, 15, "Arctis Nova");

    [Fact]
    public void TheEnginesBlockReadsBackAsMeant()
    {
        var (ok, text) = Parse(BarChannel.Block(6, 123456, 41, 63, 58, [Viper, Headset]));
        Assert.True(ok, text);
        Assert.Equal($"gpu=41;gpuTemp=63;cpuTemp=58;written=123456;n=2|{0x1532_00A6},72,1,1,15,Viper Ultimate|{0x1038_12AD},9,4,2,15,Arctis Nova", text);
        Assert.Equal(776, BarChannel.BlockBytes); // BarCore.h's static_assert
    }

    [Fact]
    public void TheEngineNeverWritesABlockKosBarRefuses()
    {
        var random = new Random(19);
        string Wild() => new(Enumerable.Range(0, random.Next(0, 80)).Select(_ => (char)random.Next(0, 0xFFFF)).ToArray());
        for (var i = 0; i < 2000; i++)
        {
            var batteries = Enumerable.Range(0, random.Next(0, 12)).Select(_ => new BarChannel.Battery((uint)random.Next(), random.Next(-50, 200),
                random.Next(2) == 0, random.Next(2) == 0, random.Next(2) == 0, (TrayGlyph)random.Next(0, 5), random.Next(-5, 300), Wild())).ToList();
            var block = BarChannel.Block((uint)random.Next(), (ulong)random.NextInt64(), random.Next(-9, 200), random.Next(-9, 300), random.Next(-9, 300), batteries);
            var (ok, why) = Parse(block);
            Assert.True(ok, $"round {i}: {why}");
        }
    }

    [Fact]
    public void ANameLosesControlCharactersAndFitsTheField()
    {
        Assert.Equal("Viper Ultimate", BarChannel.Name("Vi\u0007per\u0085 Ultimate\n"));
        Assert.Equal(BarChannel.NameChars - 1, BarChannel.Name(new string('x', 200)).Length);
        var emoji = new string('x', BarChannel.NameChars - 2) + "\U0001F5B1"; // a surrogate pair across the cut: dropped whole
        Assert.Equal(new string('x', BarChannel.NameChars - 2), BarChannel.Name(emoji));
        Assert.Equal("", BarChannel.Name(null));
    }

    public static IEnumerable<object[]> Broken()
    {
        yield return [(Action<byte[]>)(b => b[0] ^= 1), "not a KOS Bar block"];
        yield return [(Action<byte[]>)(b => b[4] = 2), "another version"];
        yield return [(Action<byte[]>)(b => b[8] = 0), "wrong size"];
        yield return [(Action<byte[]>)(b => b[12] |= 1), "being written"];
        yield return [(Action<byte[]>)(b => b[36] = 9), "too many devices"];
        yield return [(Action<byte[]>)(b => BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(24), 101)), "reading out of range"];
        yield return [(Action<byte[]>)(b => BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(32), -2)), "reading out of range"];
        yield return [(Action<byte[]>)(b => BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(44), 101)), "device out of range"];
        yield return [(Action<byte[]>)(b => b[46] = 8), "device out of range"];
        yield return [(Action<byte[]>)(b => b[47] = 5), "device out of range"];
        yield return [(Action<byte[]>)(b => b[48] = 101), "device out of range"];
        yield return [(Action<byte[]>)(b => b[52] = 0x07), "control character in a name"];
        yield return [(Action<byte[]>)(b => { for (var i = 52; i < 52 + 80; i += 2) b[i] = (byte)'a'; }), "name not terminated"];
    }

    [Theory]
    [MemberData(nameof(Broken))]
    public void ABlockWithAnythingOffIsRefusedWhole(Action<byte[]> breakIt, string why)
    {
        var block = BarChannel.Block(2, 1, 10, 50, 50, [Viper]);
        breakIt(block);
        Assert.Equal((false, why), Parse(block));
    }

    [Fact]
    public void ShortOrRandomBytesNeverPass()
    {
        var good = BarChannel.Block(2, 1, 10, 50, 50, [Viper]);
        Assert.Equal((false, "too short"), Parse(good, good.Length - 1));
        var random = new Random(1919);
        for (var i = 0; i < 20000; i++)
        {
            var bytes = new byte[random.Next(0, 1200)];
            random.NextBytes(bytes);
            if (i % 2 == 0 && bytes.Length >= 16) good.AsSpan(0, 12).CopyTo(bytes); // a right header, the rest noise
            Parse(bytes); // never crashes; noise with a right header may only pass if every field is in range
        }
        var noise = new byte[776];
        random.NextBytes(noise);
        Assert.False(Parse(noise).Ok);
    }

    static int[] Box(int l, int t, int r, int b) => [l, t, r, b];
    const int NoRoom = int.MinValue;

    [Theory]
    // bar 0..1024, tray from 846; widget 100 wide, gap 4
    [InlineData(55, 187, 0, 0, 0, 0, 742)]          // left-aligned icons (the VM): right against the tray
    [InlineData(418, 605, 0, 1, 0, 0, 742)]         // centred icons: the same
    [InlineData(55, 800, 0, 0, 0, 0, NoRoom)]       // the icons reach the tray: not shown
    [InlineData(55, 187, 0, 0, 700, 846, 596)]      // another program's window by the tray: beside it
    [InlineData(418, 605, 1, 1, 0, 0, 4)]           // the left edge, with centred icons
    [InlineData(55, 187, 1, 0, 0, 0, 742)]          // the left edge without centred icons: near the tray
    [InlineData(60, 605, 1, 1, 0, 0, NoRoom)]       // the left edge but the centred icons start too far left
    public void TheWidgetGoesBesideTheTrayOrAtTheLeftEdgeNeverOverButtons(int tasksLeft, int tasksRight, int leftEdge, int centred, int takenLeft, int takenRight, int x)
    {
        int[] taken = takenRight > 0 ? Box(takenLeft, 720, takenRight, 768) : [];
        Assert.Equal(x, KosBarPlaceX(Box(0, 720, 1024, 768), Box(846, 720, 1024, 768), Box(tasksLeft, 720, tasksRight, 768), taken, taken.Length / 4, 100, leftEdge, centred, 4));
    }

    [Fact]
    public void AVerticalTaskbarNeverHasIt() =>
        Assert.Equal(NoRoom, KosBarPlaceX(Box(0, 0, 48, 1080), Box(0, 900, 48, 1080), Box(0, 0, 48, 400), [], 0, 40, 0, 0, 4));

    [Theory]
    [InlineData(-1, -1, -1, -1, 1 | 2 | 4 | 32, 1, 0, 0)] // nothing written: the defaults
    [InlineData(63, 0, 1, 1, 63, 0, 1, 1)]
    [InlineData(64, 2, 2, -5, 1 | 2 | 4 | 32, 1, 0, 0)]   // out of range: the defaults again
    public void SettingsOutOfRangeFallBack(long parts, long all, long where, long backdrop, int show, int allMonitors, int leftEdge, int withBackdrop)
    {
        var output = new int[4];
        KosBarSettings(parts, all, where, backdrop, output);
        Assert.Equal(new[] { show, allMonitors, leftEdge, withBackdrop }, output);
        Assert.Equal((uint)show, BarHost.Parts(parts < 0 ? null : (int)parts)); // the engine reads the parts the same way
    }

    [Fact]
    public void TheWidgetIsOffUnlessTurnedOn()
    {
        Assert.False(BarHost.Enabled(null));
        Assert.False(BarHost.Enabled(0));
        Assert.False(BarHost.Enabled("1"));
        Assert.True(BarHost.Enabled(1));
    }

    [Fact]
    public void KosBarIsStartedAgainAfterAGrowingWait()
    {
        Assert.Equal(new[] { 1, 2, 4, 8, 16, 32, 32, 32 }, new[] { -1, 1, 2, 3, 4, 5, 6, 99 }.Select(n => (int)BarRestarts.Backoff(n).TotalSeconds));
        var r = new BarRestarts();
        var t = new DateTime(2026, 12, 12, 4, 0, 0, DateTimeKind.Utc);
        Assert.Equal(BarRestarts.Next.Now, r.Start(t));
        r.Ended(t.AddSeconds(5));
        Assert.Equal(BarRestarts.Next.Wait, r.Start(t.AddSeconds(6)));     // 2 s after the first end
        Assert.Equal(BarRestarts.Next.Now, r.Start(t.AddSeconds(7)));
        r.Ended(t.AddSeconds(8));
        Assert.Equal(BarRestarts.Next.Wait, r.Start(t.AddSeconds(11)));    // 4 s after the second
        Assert.Equal(BarRestarts.Next.Now, r.Start(t.AddSeconds(12)));
    }

    [Fact]
    public void KosBarIsGivenUpAfterThreeStartsUntilTurnedOffAndOn()
    {
        var r = new BarRestarts();
        var t = new DateTime(2026, 12, 12, 4, 0, 0, DateTimeKind.Utc);
        for (var i = 0; i < 3; i++) { Assert.Equal(BarRestarts.Next.Now, r.Start(t)); r.Ended(t); t = t.AddMinutes(1); }
        Assert.Equal(BarRestarts.Next.GiveUp, r.Start(t));
        Assert.Equal(BarRestarts.Next.Now, r.Start(t.AddMinutes(8)));  // the first start left KOS Start's 10-minute window
        r.Ended(t.AddMinutes(8));
        r.Off();                                                        // turned off and on: at once, a fresh count (seen missing in the VM)
        for (var i = 0; i < 3; i++) Assert.Equal(BarRestarts.Next.Now, r.Start(t.AddMinutes(8)));
        Assert.Equal(BarRestarts.Next.GiveUp, r.Start(t.AddMinutes(8)));
    }

    [Fact]
    public void KosBarIsEndedAsHungOnlyAtTheSecondMissInARow()
    {
        var r = new BarRestarts();
        Assert.False(r.Hung(true));
        Assert.False(r.Hung(false));
        Assert.False(r.Hung(true));
        Assert.True(r.Hung(true));
        r.Start(DateTime.UtcNow);                                       // a new KosBar starts with a clean count
        Assert.False(r.Hung(true));
        Assert.True(BarChannel.NotAnswering(IntPtr.Zero, 1460));        // timed out
        Assert.True(BarChannel.NotAnswering(IntPtr.Zero, 0));           // aborted: Windows already counts it hung
        Assert.False(BarChannel.NotAnswering(IntPtr.Zero, 1400));       // its window just closed
        Assert.False(BarChannel.NotAnswering(1, 0));                    // answered
    }

    [Fact]
    public void ATrayBatteryIsLowAtTheTrayLevelUnlessItCharges()
    {
        var low = BarHost.From(new PeripheralBatteryMonitor.TrayDevice("k", 7, "Mouse", TrayGlyph.Mouse, 15, false));
        Assert.True(low.Low);
        Assert.Equal(15, low.WarnAt);
        Assert.False(BarHost.From(new PeripheralBatteryMonitor.TrayDevice("k", 7, "Mouse", TrayGlyph.Mouse, 15, true)).Low);
        Assert.False(BarHost.From(new PeripheralBatteryMonitor.TrayDevice("k", 7, "Mouse", TrayGlyph.Mouse, 16, false)).Low);
        // BarCore's glyph order puts Other first
        Assert.Equal(new byte[] { 1, 2, 3, 4, 0 }, new[] { TrayGlyph.Mouse, TrayGlyph.Headset, TrayGlyph.Keyboard, TrayGlyph.Controller, TrayGlyph.Other }.Select(BarChannel.Glyph));
    }

    [Theory] // a media session's app id, opened through shell:AppsFolder on a click: a packaged app's id only
    [InlineData("SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify", true)]
    [InlineData("Microsoft.ZuneMusic_8wekyb3d8bbwe!Microsoft.ZuneMusic", true)]
    [InlineData("Spotify.exe", false)]
    [InlineData("!App", false)]
    [InlineData("Pkg_x!", false)]
    [InlineData("Pkg_x!A!B", false)]
    [InlineData("Pkg_x!..", false)]
    [InlineData(@"..\..\Windows\System32\cmd.exe!x", false)]
    [InlineData("C:/Temp/x!y", false)]
    [InlineData("Pkg_x!App x", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void OnlyAPackagedAppIdIsOpened(string? id, bool opened) => Assert.Equal(opened ? 1 : 0, KosBarPackagedAppId(id));

    [Fact]
    public void LongAppIdsAreNotOpened()
    {
        Assert.Equal(1, KosBarPackagedAppId("P_x!" + new string('a', 252)));
        Assert.Equal(0, KosBarPackagedAppId("P_x!" + new string('a', 253)));
    }

    [Fact]
    public void TheSectionIsForSystemAndAdministratorsAndKosBarsCopyIsReadOnly()
    {
        using var channel = new BarChannel();
        Assert.Equal(0u, GetSecurityInfo(channel.Section, 6, 1 | 4, IntPtr.Zero, IntPtr.Zero, out var dacl, IntPtr.Zero, out var sd)); // SE_KERNEL_OBJECT, owner and DACL
        try
        {
            Assert.True(ConvertSecurityDescriptorToStringSecurityDescriptorW(sd, 1, 1 | 4, out var text, IntPtr.Zero));
            var sddl = Marshal.PtrToStringUni(text)!;
            LocalFree(text);
            Assert.StartsWith("O:BAD:P", sddl); // owned by Administrators (never the user, who could rewrite it), protected: nothing inherited
            Assert.Equal(new[] { "BA", "SY" }, System.Text.RegularExpressions.Regex.Matches(sddl, @"\(A;;[^;]*;;;([A-Z]+)\)").Select(m => m.Groups[1].Value).Order());
            Assert.Equal(2, sddl.Count(c => c == '('));
        }
        finally { LocalFree(sd); }

        // What KosBar gets: a FILE_MAP_READ duplicate. It maps for reading only, and sees the last whole block.
        channel.Write(99, 30, 60, 55, [Viper]);
        Assert.True(BarChannel.DuplicateHandle(BarChannel.GetCurrentProcess(), channel.Section, BarChannel.GetCurrentProcess(), out var copy, 0x0004, false, 0));
        try
        {
            Assert.Equal(IntPtr.Zero, BarChannel.MapViewOfFile(copy, 0x0002, 0, 0, BarChannel.SectionBytes)); // FILE_MAP_WRITE: refused
            var view = BarChannel.MapViewOfFile(copy, 0x0004, 0, 0, BarChannel.SectionBytes);
            Assert.NotEqual(IntPtr.Zero, view);
            try
            {
                var bytes = new byte[BarChannel.BlockBytes];
                Marshal.Copy(view, bytes, 0, bytes.Length);
                Assert.Equal(0, BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(12)) & 1); // even: not being written
                Assert.StartsWith("gpu=30;gpuTemp=60;cpuTemp=55;written=99;n=1|", Parse(bytes).Text);
                channel.Write(100, 31, 60, 55, []);
                Marshal.Copy(view, bytes, 0, bytes.Length);
                Assert.Equal("gpu=31;gpuTemp=60;cpuTemp=55;written=100;n=0", Parse(bytes).Text);
            }
            finally { BarChannel.UnmapViewOfFile(view); }
        }
        finally { BarChannel.CloseHandle(copy); }
    }

    [DllImport("advapi32.dll")]
    static extern uint GetSecurityInfo(IntPtr handle, int type, uint info, IntPtr owner, IntPtr group, out IntPtr dacl, IntPtr sacl, out IntPtr sd);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
    static extern bool ConvertSecurityDescriptorToStringSecurityDescriptorW(IntPtr sd, uint revision, uint info, out IntPtr text, IntPtr length);
    [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr p);
}
