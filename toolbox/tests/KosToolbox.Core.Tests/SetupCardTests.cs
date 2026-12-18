using KosToolbox.Core.Gpu;
using KosToolbox.Core.KosState;
using KosToolbox.Core.SystemInfo;
using KosToolbox.Core.Text;
using Xunit;

namespace KosToolbox.Core.Tests;

/// <summary>The setup card's text: which lines, how they read, and that nothing private reaches it.</summary>
public class SetupCardTests
{
    // Private values, each planted where Windows really reports it (or in a structure the card reads), none of which may show.
    const string PcName = "RIG-OF-ANA", User = "ana.silva", BoardSerial = "MB-SERIAL-7731", AssetTag = "ASSET-0042", SystemSerial = "SYS-SERIAL-99",
        Uuid = "4C4C4544-0042", Mac = "AA-BB-CC-DD-EE-FF", Ip = "192.168.1.23", ProductKey = "VK7JG-NPHTM-C97JM-9MPGT-3V66T",
        UserPath = @"C:\Users\ana.silva", Disk = "Samsung SSD 990 PRO 2TB", RamSerial = "RAM-SER-1234", RamPart = "F5-6000J3038F16G",
        Slot = "DIMM_A2", Bank = "BANK 1", MonitorName = "Ana's Monitor";

    static readonly string[] Secrets = [PcName, User, BoardSerial, AssetTag, SystemSerial, Uuid, Mac, Ip, ProductKey, UserPath, Disk, RamSerial, RamPart, Slot, Bank, MonitorName];

    static SmbiosStructure S(byte type, int length, Action<byte[]> fill, params string[] strings)
    {
        var data = new byte[length];
        data[0] = type;
        data[1] = (byte)length;
        fill(data);
        return new SmbiosStructure(type, data, strings);
    }

    /// <summary>Type 1 (system): maker, product, version, serial (and UUID bytes).</summary>
    static SmbiosStructure System() => S(1, 0x1B, d => { d[4] = 1; d[5] = 2; d[6] = 3; d[7] = 4; }, "Ana PC Co", UserPath, Disk, SystemSerial);
    /// <summary>Type 2 (baseboard): maker, product, version, serial, asset tag.</summary>
    static SmbiosStructure Board(string maker = "ASUSTeK COMPUTER INC.", string product = "ROG STRIX B650-A GAMING WIFI") =>
        S(2, 0x0F, d => { d[4] = 1; d[5] = 2; d[6] = 3; d[7] = 4; d[8] = 5; }, maker, product, "Rev 1.xx", BoardSerial, AssetTag);
    /// <summary>Type 11 (OEM strings): anything the maker or the owner wrote.</summary>
    static SmbiosStructure Oem() => S(11, 5, d => d[4] = 5, Mac, Ip, ProductKey, Uuid, PcName);
    /// <summary>Type 17 (memory device): 16 GB DDR5 at 6000 MT/s, with its slot, bank, maker, serial and part number.</summary>
    static SmbiosStructure Dimm(ushort mb = 16384, ushort mts = 6000) => S(17, 0x28, d =>
    {
        BitConverter.GetBytes(mb).CopyTo(d, 0x0C);
        d[0x0E] = 0x09; d[0x10] = 1; d[0x11] = 2; d[0x12] = 0x22; d[0x17] = 3; d[0x18] = 4; d[0x1A] = 5;
        BitConverter.GetBytes(mts).CopyTo(d, 0x15);
        BitConverter.GetBytes(mts).CopyTo(d, 0x20);
    }, Slot, Bank, "G Skill", RamSerial, RamPart);

    static SetupReadings Readings(IReadOnlyList<string>? gpus = null, IReadOnlyList<SmbiosStructure>? smbios = null, string? kos = "4.0.0") => new(
        "AMD Ryzen 7 7800X3D 8-Core Processor", gpus ?? ["NVIDIA GeForce RTX 4080 SUPER"],
        smbios ?? [System(), Board(), Oem(), Dimm(), Dimm()],
        new WinDisplay(@"\\.\DISPLAY1", MonitorName, 1, true, 0, 0, 2560, 1440, 165, 0),
        "Windows 10 Pro", "25H2", "26200", "9974", kos, KosProfile.Advanced, kos is null ? null : 123, [PcName, User]);

    static Dictionary<string, IReadOnlyList<string>> Lines(SetupCardModel m) => m.Lines.ToDictionary(l => l.Label, l => l.Values);

    [Fact]
    public void TheCardShowsTheHardwareWindowsAndKos()
    {
        using var _ = UiLanguage.Use(false);
        var m = SetupCard.Build(Readings());
        Assert.Equal("My setup", m.Title);
        Assert.Equal("KOS 4.0.0 · Advanced profile", m.Kos);
        Assert.Equal(["Processor", "Graphics", "Memory", "Motherboard", "Display", "Windows", "KOS settings"], m.Lines.Select(l => l.Label));
        var lines = Lines(m);
        Assert.Equal(["AMD Ryzen 7 7800X3D 8-Core Processor"], lines["Processor"]);
        Assert.Equal(["NVIDIA GeForce RTX 4080 SUPER"], lines["Graphics"]);
        Assert.Equal(["32 GB · DDR5 · 6000 MT/s · 2 × 16 GB"], lines["Memory"]);
        Assert.Equal(["ASUSTeK COMPUTER INC. ROG STRIX B650-A GAMING WIFI"], lines["Motherboard"]);
        Assert.Equal(["2560 × 1440 · 165 Hz"], lines["Display"]);
        Assert.Equal(["Windows 11 Pro 25H2 · 26200.9974"], lines["Windows"]); // ProductName still says 10 on Windows 11
        Assert.Equal(["123 in place"], lines["KOS settings"]);
    }

    [Fact]
    public void InPortugueseTheLabelsAreTranslated()
    {
        using var _ = UiLanguage.Use(true);
        var m = SetupCard.Build(Readings());
        Assert.Equal("Meu setup", m.Title);
        Assert.Equal("KOS 4.0.0 · perfil Avançado", m.Kos);
        Assert.Equal(["Processador", "Placa de vídeo", "Memória", "Placa-mãe", "Tela", "Windows", "Ajustes do KOS"], m.Lines.Select(l => l.Label));
        Assert.Equal(["123 no lugar"], Lines(m)["Ajustes do KOS"]);
    }

    [Fact]
    public void NoSerialSlotNameAddressKeyPathOrDiskReachesTheCard()
    {
        var text = string.Join("\n", SetupCard.Build(Readings()).Texts);
        foreach (var secret in Secrets) Assert.DoesNotContain(secret, text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void AValueWithThePcsOrTheUsersNameIsDropped()
    {
        // A board renamed by its owner, and a GPU name that carries the PC's name: both left off, in any case.
        var r = Readings(gpus: ["NVIDIA GeForce RTX 4080", "rig-of-ana virtual GPU"], smbios: [Board(maker: "Built by ANA.SILVA"), Dimm()]);
        var m = SetupCard.Build(r);
        var lines = Lines(m);
        Assert.Equal(["NVIDIA GeForce RTX 4080"], lines[Txt.CardGpu]);
        Assert.False(lines.ContainsKey(Txt.CardBoard));
        Assert.DoesNotContain(m.Texts, t => t.Contains(User, StringComparison.OrdinalIgnoreCase) || t.Contains(PcName, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void TwoGraphicsCardsAreTwoRowsAndAThirdIsLeftOff()
    {
        Assert.Equal(["AMD Radeon(TM) Graphics", "NVIDIA GeForce RTX 4090"],
            Lines(SetupCard.Build(Readings(gpus: ["AMD Radeon(TM) Graphics", "NVIDIA GeForce RTX 4090"])))[Txt.CardGpu]);
        Assert.Equal(2, Lines(SetupCard.Build(Readings(gpus: ["A GPU", "B GPU", "C GPU"])))[Txt.CardGpu].Count);
    }

    [Fact]
    public void WithoutKosTheCardIsHardwareAndWindowsOnly()
    {
        var m = SetupCard.Build(Readings(kos: null));
        Assert.Null(m.Kos);
        Assert.DoesNotContain(m.Lines, l => l.Label == Txt.CardKosState);
    }

    [Fact]
    public void WhatIsMissingIsLeftOffNotShownEmpty()
    {
        var m = SetupCard.Build(new SetupReadings(null, [], [], null, null, null, null, null, null, null, null, []));
        Assert.Empty(m.Lines);
        Assert.Null(m.Kos);
    }

    [Fact]
    public void MemoryOfMixedModulesListsEachSize()
    {
        Assert.Equal("24 GB · DDR5 · 6000 MT/s · 16 GB + 8 GB", SetupCard.Memory(HardwareInfo.Modules([Dimm(), Dimm(8192, 4800)])));
        Assert.Null(SetupCard.Memory([]));
    }

    [Theory]
    [InlineData("Windows 10 Pro", "22H2", "19045", "5247", "Windows 10 Pro 22H2 · 19045.5247")]
    [InlineData("Windows 10 Home", "24H2", "26100", null, "Windows 11 Home 24H2 · 26100")]
    [InlineData("Windows 10 Pro", null, null, null, "Windows 10 Pro")]
    public void WindowsReadsItsVersionFromTheBuild(string product, string? version, string? build, string? ubr, string expected) =>
        Assert.Equal(expected, SetupCard.Windows(product, version, build, ubr));

    [Fact]
    public void InPlaceIsTheComparedItemsThatDontDiffer()
    {
        static KosItem Item(string id, KosSection s) => new(id, s, KosArea.Registry, "t", "p", "e", "c", "d");
        var report = new KosReport([Item("e:1", KosSection.Outside), Item("tweak:x", KosSection.Toolbox), Item("s:3|v", KosSection.Other)],
            10, 0, null, null, new KosSnapshot(), new KosSnapshot());
        Assert.Equal(8, report.InPlace); // the "s:" value isn't one of the 10 compared
    }

    [Theory]
    [InlineData(0x31B, true)]   // a GeForce: render, display, hybrid discrete…
    [InlineData(0x105, false)]  // Microsoft Basic Render Driver: a software device
    [InlineData(0x43, false)]   // an indirect (virtual) display
    public void SoftwareAndVirtualAdaptersAreNotGraphicsCards(int type, bool listed) => Assert.Equal(listed, DisplayAdapters.Listed(type));
}
