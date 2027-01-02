using KosToolbox.Core.Peripherals;
using KosToolbox.Core.Peripherals.Ajazz;
using KosToolbox.Core.Peripherals.Hid;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>
/// The AK820 driver on the friend's keyboard as Windows lists it (2026-12-30: 1A2C:6E81 REV 0008, two interfaces). Its report lengths and
/// version answer are the 1A2C:9605 twin's as published: not checked on hardware.
/// </summary>
[Collection("PeripheralDriver statics")]
public sealed class Ak820DriverTests : IDisposable
{
    static HidCollection Col(string hw, ushort page, ushort usage, int output = 0, int feature = 0, ushort pid = 0x6E81) =>
        new($@"\\?\hid#vid_1a2c&pid_{pid:x4}&{hw}#7&2&0&0000#{{4d1e55b2-f16f-11cf-88cb-001111000030}}", 0x1A2C, pid, 0x0008, page, usage, 8, output, feature, "AK820", null, false);

    static HidDevice Keyboard(ushort pid = 0x6E81, ushort page = 0xFF01, int length = 8) => new("ak820", new[]
    {
        Col("mi_00", 0x0001, 0x0006, pid: pid), Col("mi_01&col03", 0xFF00, 0x0001, pid: pid), Col("mi_01&col07", page, 0x0001, length, length, pid),
    });

    sealed class Board(HidCollection c, Ak820DriverTests test) : IHidTransport
    {
        public HidCollection Collection { get; } = c;
        public byte[] GetFeature(byte reportId) => reportId == 7 ? test._answer : throw new NotSupportedException();
        public void Write(byte reportId, ReadOnlySpan<byte> payload, int timeoutMs = 500) => test._written.Add(HidBuffer.Build(reportId, payload, Collection.OutputLength));
        public void SetFeature(byte reportId, ReadOnlySpan<byte> payload) => throw new NotSupportedException();
        public byte[]? Read(int timeoutMs = 500) => throw new NotSupportedException();
        public byte[] GetInputReport(byte reportId) => throw new NotSupportedException();
        public void FlushQueue() => throw new NotSupportedException();
    }

    readonly string _store = Path.Combine(Path.GetTempPath(), $"kos-ak820-{Guid.NewGuid():N}.json");
    readonly Func<HidCollection, bool, IHidTransport> _oldOpener = PeripheralDriver.Opener;
    readonly List<byte[]> _written = new();
    readonly List<ushort> _opened = new();
    byte[] _answer = { 7, 1, 0x16, 0, 0, 0, 0, 0 };

    public Ak820DriverTests()
    {
        Ak820Driver.LastSetPath = _store;
        PeripheralDriver.Opener = (c, _) => { _opened.Add(c.UsagePage); return new Board(c, this); };
    }

    public void Dispose()
    {
        Ak820Driver.LastSetPath = null;
        PeripheralDriver.Opener = _oldOpener;
        File.Delete(_store);
    }

    static Ak820Driver Driver() => Assert.IsType<Ak820Driver>(PeripheralRegistry.Claim(Keyboard()));

    [Fact]
    public void OnlyThisKeyboardsLightCollectionIsClaimed_AndNothingIsOpenedForIt()
    {
        Assert.False(Driver().Tested);
        Assert.Null(Ak820Driver.Claim(Keyboard(pid: 0x9605)));  // the twin: its own report kind and brightness scale
        Assert.Null(Ak820Driver.Claim(Keyboard(pid: 0xA036)));  // AK820 Max Plus
        Assert.Null(Ak820Driver.Claim(Keyboard(page: 0xFF02)));
        Assert.Null(Ak820Driver.Claim(Keyboard(length: 65)));
        Assert.Empty(_opened);
    }

    [Fact]
    public void AReadAsksOnlyTheVersion_AndSaysNoLightWasSet()
    {
        var driver = Driver();
        Assert.Equal("1.16", driver.Read().Firmware);
        Assert.Null(driver.Light);
        Assert.Null(driver.ReadBattery());
        Assert.Equal(new ushort[] { 0xFF01 }, _opened);         // the battery refresh opens nothing
        Assert.Empty(_written);
        Assert.Empty(driver.Writable);                          // gamemode and the phone have nothing to write
    }

    [Theory]
    [InlineData(1, 4, 3, "07 FF FF 00 04 02 00 00")]
    [InlineData(3, 1, 1, "07 FF FF 02 01 00 00 00")]
    [InlineData(20, 4, 5, "07 FF FF 13 04 04 00 00")]
    public void ALightIsOneReport_KeptForTheNextRead(int mode, int brightness, int speed, string report)
    {
        var light = new Ak820Light(mode, brightness, speed);
        Driver().SetLight(light);
        Assert.Equal(report, BitConverter.ToString(Assert.Single(_written)).Replace('-', ' '));
        var again = Driver();
        again.Read();
        Assert.Equal(light, again.Light);
    }

    [Theory]
    [InlineData(2, 4, 3)]
    [InlineData(0, 4, 3)]
    [InlineData(21, 4, 3)]
    [InlineData(1, 0, 3)]
    [InlineData(1, 5, 3)]
    [InlineData(1, 4, 0)]
    [InlineData(1, 4, 6)]
    public void AValueTheKeyboardDoesntHaveIsRefusedBeforeItIsOpened_AndIgnoredInTheFile(int mode, int brightness, int speed)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Driver().SetLight(new(mode, brightness, speed)));
        Assert.Empty(_opened);
        File.WriteAllText(_store, $$"""{ "Light": { "Mode": {{mode}}, "Brightness": {{brightness}}, "Speed": {{speed}} } }""");
        var driver = Driver();
        driver.Read();
        Assert.Null(driver.Light);
    }

    [Theory]
    [InlineData(true)]   // a read-only file: UnauthorizedAccessException
    [InlineData(false)]  // a folder that can't be made: IOException
    public void ALightThatWasSentIsNotAFailureWhenItCantBeKept(bool readOnly)
    {
        File.WriteAllText(_store, "{}");
        if (readOnly) File.SetAttributes(_store, FileAttributes.ReadOnly);
        else Ak820Driver.LastSetPath = Path.Combine(_store, "light.json");
        try
        {
            var driver = Driver();
            driver.SetLight(new(5, 2, 3));
            Assert.Single(_written);
            Assert.Equal(new Ak820Light(5, 2, 3), driver.Light);
            Assert.Equal("{}", File.ReadAllText(_store));
        }
        finally { File.SetAttributes(_store, FileAttributes.Normal); }
    }

    [Theory]
    [InlineData("07 00 00 00 00 00 00 00")]
    [InlineData("00 01 16 00 00 00 00 00")]
    public void WithoutTheVersionAnswerNothingIsWritten(string answer)
    {
        _answer = Convert.FromHexString(answer.Replace(" ", ""));
        Assert.Throws<PeripheralException>(() => Driver().SetLight(new(1, 4, 3)));
        Assert.Empty(_written);
        Assert.False(File.Exists(_store));
    }
}
