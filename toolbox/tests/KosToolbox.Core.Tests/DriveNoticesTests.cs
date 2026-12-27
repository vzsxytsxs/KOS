using System.Buffers.Binary;
using KosToolbox.Core.Storage;
using Xunit;
using Xunit.Abstractions;

namespace KosToolbox.Core.Tests;

public class DriveNoticesTests(ITestOutputHelper output)
{
    // What Windows answered for this PC's hard disk (ST1000DM010) on 2026-12-27: 28 °C, warning limit 55 °C, no critical limit.
    static byte[] HardDisk() => Convert.FromHexString("28000000280000000080370001000000000000000000000000001C0037000D000000000000000000");

    [Fact]
    public void TheLimitIsTheDrivesOwn()
    {
        Assert.Equal((28, 55), DriveNotices.Temperature(HardDisk()));
        var hot = HardDisk();
        hot[26] = 55;
        var (now, limit) = DriveNotices.Temperature(hot)!.Value;
        Assert.True(new DriveHeat(0, "X", now, limit).IsHot);
        Assert.False(new DriveHeat(0, "X", now - 1, limit).IsHot);
    }

    [Theory]
    [InlineData(10, 0x8000)] // no warning limit
    [InlineData(10, 0)]
    [InlineData(26, 0x8000)] // no temperature
    [InlineData(12, 0)]      // no sensor
    public void ADriveThatDoesntSayIsNeverHot(int at, int value)
    {
        var d = HardDisk();
        d[26] = 99; // over any limit
        BinaryPrimitives.WriteUInt16LittleEndian(d.AsSpan(at), (ushort)value);
        Assert.Null(DriveNotices.Temperature(d));
        Assert.Null(DriveNotices.Temperature(d.AsSpan(0, 20)));
    }

    [Fact]
    public void AnNvmeDriveSaysItInKelvins()
    {
        byte[] identify = new byte[4096], log = new byte[512];
        BinaryPrimitives.WriteUInt16LittleEndian(log.AsSpan(1), 306);
        Assert.Null(DriveNotices.NvmeTemperature(identify, log)); // no limit reported
        BinaryPrimitives.WriteUInt16LittleEndian(identify.AsSpan(266), 343);
        Assert.Equal((33, 70), DriveNotices.NvmeTemperature(identify, log));
        log.AsSpan(1, 2).Clear();
        Assert.Null(DriveNotices.NvmeTemperature(identify, log));
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(0, false)]
    public void AHardDiskIsTheOneWithASeekPenalty(byte penalty, bool expected)
    {
        Assert.Equal(expected, DriveNotices.SeekPenalty([12, 0, 0, 0, 12, 0, 0, 0, penalty, 0, 0, 0]));
        Assert.False(DriveNotices.SeekPenalty([12, 0, 0, 0]));
    }

    [Fact]
    public void ADynamicDisksVolumeSaysWhichDisksItIsOn()
    {
        var d = new byte[8 + 3 * 24];
        d[0] = 2; d[8] = 1; d[32] = 4; d[56] = 9; // two extents; the third is only room
        Assert.Equal([1, 4], DriveNotices.Disks(d));
        d[0] = 200; // more than what came back
        Assert.Equal([1, 4, 9], DriveNotices.Disks(d));
        Assert.Empty(DriveNotices.Disks([1, 0, 0]));
    }

    [Theory]
    [InlineData(@"D:\Games\X", @"\\.\D:")]
    [InlineData(@"\\server\games", null)]
    [InlineData("Games", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void OnlyAFolderOnADriveLetterIsAsked(string? folder, string? volume) => Assert.Equal(volume, DriveNotices.Volume(folder));

    [Fact]
    public void OneNoticePerGamemodeSession()
    {
        var w = new DriveHeatWatch();
        DriveHeat[] cool = [new(0, "X", 40, 55)], hot = [new(0, "X", 60, 55)];
        Assert.False(w.Due(false, 0));
        Assert.True(w.Due(true, 1000));
        Assert.False(w.Say(cool));
        Assert.False(w.Due(true, 1000 + DriveHeatWatch.IntervalMs - 1));
        Assert.True(w.Due(true, 1000 + DriveHeatWatch.IntervalMs));
        Assert.True(w.Say(hot));
        Assert.False(w.Say(hot));
        Assert.False(w.Due(true, 10_000_000)); // said: not even read again
        Assert.False(w.Due(false, 10_000_001));
        Assert.False(w.Say(hot)); // an answer that came after gamemode ended
        Assert.True(w.Due(true, 10_000_002)); // the next session
        Assert.True(w.Say(hot));
    }

    /// <summary>What this PC's drives say (printed): any answer is fine, none may throw.</summary>
    [Fact]
    public void ThisPcsDrivesAreRead()
    {
        for (var i = 0; i < 4; i++) output.WriteLine($"disk {i}: {DriveNotices.Heat(i)?.ToString() ?? "says no limit"}");
        Assert.True(DriveNotices.Awake(@"\\.\" + Path.GetPathRoot(Environment.SystemDirectory)![..2])); // Windows runs from it
        Assert.False(DriveNotices.Awake(@"\\.\PhysicalDrive99"));
        foreach (var d in DriveInfo.GetDrives()) output.WriteLine($"{d.Name} hard disk: {DriveNotices.IsHardDisk(d.Name)}");
        Assert.All(DriveNotices.Hot(), h => Assert.True(h.NowC >= h.LimitC));
    }
}
