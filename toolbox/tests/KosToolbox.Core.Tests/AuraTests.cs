using KosToolbox.Core.Peripherals.Asus;
using KosToolbox.Core.Peripherals.Hid;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>The ASUS Aura USB controller: only the two read requests can be built, replies are matched by header, the probe report.</summary>
public class AuraTests
{
    static byte[] Hex(string s) => Convert.FromHexString(s.Replace(" ", ""));

    static HidCollection Col(ushort pid, ushort page, int input, int output, string product = "AURA LED Controller") =>
        new($@"\\?\hid#vid_0b05&pid_{pid:x4}&mi_02#8&1&0&0000#{{4d1e55b2-f16f-11cf-88cb-001111000030}}", 0x0B05, pid, 0x0100, page, 0x00A1,
            input, output, 0, product, Guid.NewGuid(), false);

    // A firmware reply as the sources describe it (EC 02, then the ASCII name) and a table reply with the table at [4] (X570: 1E 9F first).
    static byte[] FirmwareReply(string name)
    {
        var r = new byte[65];
        r[0] = 0xEC; r[1] = 0x02;
        System.Text.Encoding.ASCII.GetBytes(name).CopyTo(r, 2);
        return r;
    }

    static byte[] TableReply(byte argb, byte mainboardLeds, byte rgbHeaders)
    {
        var r = new byte[65];
        r[0] = 0xEC; r[1] = 0x30;
        r[4] = 0x1E; r[5] = 0x9F;
        r[4 + 0x02] = argb; r[4 + 0x1B] = mainboardLeds; r[4 + 0x1D] = rgbHeaders;
        return r;
    }

    /// <summary>The controller: queues its replies to each request, after an unrelated report another program caused.</summary>
    sealed class AuraSim(HidCollection c, Func<byte, byte[]?> answer) : IHidTransport
    {
        readonly Queue<byte[]> _in = new();
        public List<byte[]> Sent { get; } = new();
        public HidCollection Collection { get; } = c;
        public void Write(byte reportId, ReadOnlySpan<byte> payload, int timeoutMs = 500)
        {
            var b = HidBuffer.Build(reportId, payload, Collection.OutputLength);
            Sent.Add(b);
            _in.Enqueue(Hex("EC 40 00 00 00")); // someone else's traffic
            if (answer(b[1]) is { } r) _in.Enqueue(r);
        }
        public byte[]? Read(int timeoutMs = 500) => _in.Count > 0 ? _in.Dequeue() : null;
        public void FlushQueue() => _in.Clear();
        public void SetFeature(byte reportId, ReadOnlySpan<byte> payload) => throw new NotSupportedException();
        public byte[] GetFeature(byte reportId) => throw new NotSupportedException();
        public byte[] GetInputReport(byte reportId) => throw new NotSupportedException();
    }

    [Fact]
    public void OnlyTheTwoReadRequestsCanBeBuilt()
    {
        var built = Enumerable.Range(0, 256).Where(b =>
        {
            try { AuraLink.Payload((byte)b); return true; }
            catch (ArgumentOutOfRangeException) { return false; }
        }).ToList();
        Assert.Equal(new[] { 0x82, 0xB0 }, built);
        Assert.Throws<ArgumentOutOfRangeException>(() => AuraLink.Request(new AuraSim(Col(0x18F3, 0xFF72, 65, 65), _ => null), 0x3F));
    }

    [Fact]
    public void RequestSendsEcAndTheCommandAndSkipsOtherReplies()
    {
        var sim = new AuraSim(Col(0x18F3, 0xFF72, 65, 65), cmd => cmd == 0x82 ? FirmwareReply("AULA3-AR32-0207") : null);
        var reply = AuraLink.Request(sim, AuraLink.FirmwareRequest);
        Assert.NotNull(reply);
        Assert.Equal("AULA3-AR32-0207", AuraLink.Firmware(reply!));
        var sent = Assert.Single(sim.Sent);
        Assert.Equal(65, sent.Length);
        Assert.Equal(new byte[] { 0xEC, 0x82 }, sent[..2]);
        Assert.All(sent[2..], b => Assert.Equal(0, b));
    }

    [Fact]
    public void NoReplyRetriesOnceThenGivesUp()
    {
        var sim = new AuraSim(Col(0x18F3, 0xFF72, 65, 65), _ => null);
        Assert.Null(AuraLink.Request(sim, AuraLink.ConfigRequest, timeoutMs: 20));
        Assert.Equal(2, sim.Sent.Count);
    }

    [Fact]
    public void TableIsReadFromReplyOffsetFour()
    {
        var table = AuraLink.Table(TableReply(argb: 1, mainboardLeds: 8, rgbHeaders: 2))!;
        Assert.Equal(new byte[] { 0x1E, 0x9F }, table.Bytes[..2]);
        Assert.Equal(60, table.Bytes.Length);
        Assert.Equal(1, table.ArgbHeaders);
        Assert.Equal(8, table.MainboardLeds);
        Assert.Equal(2, table.RgbHeaders);
        Assert.Equal(0, AuraLink.Table(TableReply(1, mainboardLeds: 1, rgbHeaders: 2))!.RgbHeaders); // more headers than LEDs: none
        Assert.Null(AuraLink.Table(new byte[63]));
    }

    [Fact]
    public void OnlyAuraCollectionsAreCandidates()
    {
        Assert.True(AuraLink.IsCandidate(Col(0x18F3, 0xFF72, 65, 65)));
        Assert.True(AuraLink.IsCandidate(Col(0x1ABC, 0xFF72, 65, 65, "AURA LED Controller"))); // an unknown PID that names itself
        Assert.False(AuraLink.IsCandidate(Col(0x1866, 0xFF31, 65, 65, "ROG keyboard")));       // another ASUS device
        Assert.False(AuraLink.IsCandidate(Col(0x18F3, 0x0001, 65, 65)));                        // not a vendor page
        Assert.False(AuraLink.IsCandidate(Col(0x18F3, 0xFF72, 64, 64)));                        // can't hold the 65-byte reports
        Assert.True(AuraLink.IsCandidate(Col(0x18F3, 0xFF72, 65, 129)));                        // a known PID with a longer report too
        Assert.False(AuraLink.IsCandidate(Col(0x1ABC, 0xFF72, 65, 129, "AURA thing")));         // by name only: exactly 65
        Assert.False(AuraLink.IsCandidate(Col(0x18F3, 0xFF72, 65, 65) with { VendorId = 0x1B1C }));
    }

    [Fact]
    public void ReportWithoutAController()
    {
        var keyboard = new HidDevice("kb", new[] { Col(0x1866, 0xFF31, 65, 65, "ROG keyboard") });
        var opened = 0;
        var text = AuraReport.Build(new[] { keyboard }, c => { opened++; throw new InvalidOperationException(); }, "ASUSTeK X", Array.Empty<string>());
        Assert.Equal(0, opened); // the keyboard is listed, never opened
        Assert.Contains("RESULT: NO Aura USB controller found. The board's lights may be on SMBus", text);
        Assert.Contains("0B05:1866 rev 0100 'ROG keyboard'", text);
        Assert.DoesNotContain(@"\\?\", text); // no device path
    }

    [Fact]
    public void ReportReadsTheControllerAndSendsOnlyReads()
    {
        AuraSim? sim = null;
        var board = new HidDevice("mb", new[] { Col(0x18F3, 0xFF72, 65, 65) });
        var text = AuraReport.Build(new[] { board }, c => sim = new AuraSim(c, cmd => cmd switch
        {
            0x82 => FirmwareReply("AULA3-AR32-0207"),
            0xB0 => TableReply(1, 8, 2),
            _ => null,
        }), "ASUSTeK TUF GAMING X570-PLUS_BR, BIOS 5003", new[] { "LightingService (service)" });
        Assert.Contains("RESULT: 18F3 'AULA3-AR32-0207' ARGB 1, mainboard LEDs 8 (12 V headers 2)", text);
        Assert.DoesNotContain("UNEXPECTED", text);
        Assert.Contains("ASUS software running: LightingService (service)", text);
        Assert.Contains("    00: 1E 9F 01 00 00 00", text);
        Assert.Equal(new[] { 0x82, 0xB0 }, sim!.Sent.Select(b => (int)b[1]));
        Assert.All(sim.Sent, b => Assert.Equal(0xEC, b[0]));
    }

    [Fact]
    public void ControllerThatIsThereButSilentIsNeverCalledSmbus()
    {
        var board = new HidDevice("mb", new[] { Col(0x18F3, 0xFF72, 65, 65) });
        var silent = AuraReport.Build(new[] { board }, c => new AuraSim(c, _ => null), "b", new[] { "LightingService (running)" });
        Assert.Contains("RESULT: Aura device 0B05:18F3 FOUND but NOT READ: 18F3 MI 2 gave no reply. ASUS lighting software is running", silent);
        Assert.DoesNotContain("SMBus", silent);

        var locked = AuraReport.Build(new[] { board }, _ => throw new System.ComponentModel.Win32Exception(5), "b", Array.Empty<string>());
        Assert.Contains("FOUND but NOT READ: 18F3 MI 2 failed (", locked); // the Win32 message is in the PC's language

        var oddShape = new HidDevice("mb", new[] { Col(0x18F3, 0xFF72, 33, 33) });
        var odd = AuraReport.Build(new[] { oddShape }, _ => throw new InvalidOperationException("never opened"), "b", Array.Empty<string>());
        Assert.Contains("FOUND but NOT READ: no collection with the expected reports (see the caps below)", odd);
    }

    [Fact]
    public void UnexpectedFirmwareIsFlagged() =>
        Assert.EndsWith("UNEXPECTED firmware (not AULA3-...)",
            AuraReport.Summary(new[] { "18F3 'AUTA0-S072-0101' ARGB 1" }, Array.Empty<string>(), new[] { "0B05:18F3" }, false));

    [Fact]
    public void DeviceTextIsPrintedWithoutControlCharacters()
    {
        Assert.Equal("Mouse?2", AuraReport.Printable("Mouse\n2"));
        Assert.Equal("a?b?c?d", AuraReport.Printable(new string(new[] { 'a', (char)0x202E, 'b', (char)0x2028, 'c', (char)0x2029, 'd' }))); // bidi override, line and paragraph separators
        Assert.Equal("AULA3-?X", AuraLink.Firmware(Hex("EC 02 41 55 4C 41 33 2D 07 58 00")));
    }
}
