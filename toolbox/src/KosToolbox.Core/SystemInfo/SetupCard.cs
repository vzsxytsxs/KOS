using System.Globalization;
using KosToolbox.Core.Gpu;
using KosToolbox.Core.KosState;
using KosToolbox.Core.Persistence;
using KosToolbox.Core.Text;
using Microsoft.Win32;

namespace KosToolbox.Core.SystemInfo;

/// <summary>
/// What the setup card is made from, as Windows reports it: the SMBIOS table and the display come whole (serial numbers, slots and
/// names included), so <see cref="SetupCard.Build"/> is what decides what shows. <see cref="Private"/> is the PC's and the user's
/// names: a value that contains one is dropped.
/// </summary>
public sealed record SetupReadings(string? Cpu, IReadOnlyList<string> Gpus, IReadOnlyList<SmbiosStructure> Smbios, WinDisplay? Display,
    string? WindowsProduct, string? WindowsVersion, string? WindowsBuild, string? Ubr,
    string? KosVersion, KosProfile? Profile, int? KosInPlace, IReadOnlyList<string> Private);

/// <summary>A line of the card: its label and one value per row (two GPUs are two rows).</summary>
public sealed record SetupLine(string Label, IReadOnlyList<string> Values);

public sealed record SetupCardModel(string Title, string? Kos, IReadOnlyList<SetupLine> Lines)
{
    /// <summary>Every text the card shows.</summary>
    public IEnumerable<string> Texts => Lines.SelectMany(l => l.Values.Prepend(l.Label)).Prepend(Title).Concat(Kos is null ? [] : [Kos]);
}

/// <summary>
/// The "Share my setup" card: hardware, Windows and what KOS did, for the user to paste wherever they want (nothing is sent). Only
/// these values are read, and the card never shows a serial number, a slot or part number, the PC's or the user's name, an address,
/// a key, a path or a disk.
/// </summary>
public static class SetupCard
{
    public const int Width = 1200, Height = 630;
    /// <summary>Rows for graphics cards; the rest would not fit.</summary>
    public const int MaxGpus = 2;

    public static SetupCardModel Build(SetupReadings r)
    {
        var lines = new List<SetupLine>();
        void Add(string label, params string?[] values)
        {
            var shown = values.Where(v => !string.IsNullOrWhiteSpace(v) && !IsPrivate(v!, r.Private)).Select(v => v!.Trim()).ToList();
            if (shown.Count > 0) lines.Add(new SetupLine(label, shown));
        }

        Add(Txt.CardCpu, r.Cpu);
        Add(Txt.CardGpu, r.Gpus.Take(MaxGpus).ToArray());
        Add(Txt.CardMemory, Memory(HardwareInfo.Modules(r.Smbios)));
        Add(Txt.CardBoard, Board(r.Smbios));
        Add(Txt.CardDisplay, r.Display is { Width: > 0, Height: > 0 } d ? $"{d.Width} × {d.Height}{(d.Hz > 1 ? $" · {d.Hz} Hz" : "")}" : null);
        Add("Windows", Windows(r.WindowsProduct, r.WindowsVersion, r.WindowsBuild, r.Ubr));
        if (r.KosVersion is not null && r.KosInPlace is { } inPlace) Add(Txt.CardKosState, Txt.CardInPlace(inPlace));
        var kos = r.KosVersion is null ? null : Txt.CardKos(r.KosVersion, r.Profile);
        return new SetupCardModel(Txt.CardTitle, kos, lines);
    }

    /// <summary>The PC's or the user's name inside a value (3 letters or more, any case).</summary>
    internal static bool IsPrivate(string value, IReadOnlyList<string> names) =>
        names.Any(n => n.Trim().Length >= 3 && value.Contains(n.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>"32 GB · DDR5 · 6000 MT/s · 2 × 16 GB": total, type, speed and the modules (size only).</summary>
    internal static string? Memory(IReadOnlyList<MemoryModule> modules)
    {
        if (modules.Count == 0) return null;
        static string Gb(ulong mb) => (mb / 1024.0).ToString("0.#", CultureInfo.InvariantCulture) + " GB";
        var parts = new List<string> { Gb((ulong)modules.Sum(m => (long)m.SizeMb)) };
        if (modules.Select(m => m.Type).FirstOrDefault(t => t is not null) is { } type) parts.Add(type);
        if (modules.Max(m => m.SpeedMts) is { } mts) parts.Add($"{mts} MT/s");
        parts.Add(modules.Select(m => m.SizeMb).Distinct().Count() == 1 ? $"{modules.Count} × {Gb(modules[0].SizeMb)}" : string.Join(" + ", modules.Select(m => Gb(m.SizeMb))));
        return string.Join(" · ", parts);
    }

    /// <summary>The baseboard's maker and product (SMBIOS type 2), never its serial or asset tag.</summary>
    internal static string? Board(IReadOnlyList<SmbiosStructure> table) =>
        table.FirstOrDefault(s => s.Type == 2) is { } b && string.Join(" ", new[] { b.Text(0x04), b.Text(0x05) }.Where(t => t is not null)) is { Length: > 0 } s ? s : null;

    /// <summary>"Windows 11 Pro 25H2 · 26200.9974". Windows 11 still says "Windows 10" in ProductName: the build says which.</summary>
    internal static string? Windows(string? product, string? version, string? build, string? ubr)
    {
        if (product is null) return null;
        if (int.TryParse(build, out var b) && b >= 22000) product = product.Replace("Windows 10", "Windows 11", StringComparison.Ordinal);
        var name = version is null ? product : $"{product} {version}";
        return build is null ? name : $"{name} · {build}{(ubr is null ? "" : "." + ubr)}";
    }

    /// <summary>What this PC reports now. A part that can't be read is left off the card. <paramref name="kosCheck"/> runs the KOS state check (seconds).</summary>
    public static SetupReadings Read(string appVersion, Func<KosReport?> kosCheck)
    {
        T? Try<T>(string what, Func<T?> read)
        {
            try { return read(); }
            catch (Exception ex) { Log.Warn($"Setup card: {what} not read: {ex.Message}"); return default; }
        }
        object? Reg(string key, string name)
        {
            using var k = Registry.LocalMachine.OpenSubKey(key);
            return k?.GetValue(name);
        }
        using var cv = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
        // KOS is installed when its setup wrote currentver; on another Windows the card is hardware and Windows only.
        var kos = Try("KOS", () => Reg(@"SOFTWARE\TheKOS", "currentver") is not null);
        return new SetupReadings(
            Try("processor", () => (Reg(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString") as string)?.Trim()),
            Try("graphics", DisplayAdapters.Names) ?? [],
            Try("SMBIOS", Smbios.Read) ?? [],
            Try("display", () => WindowsDisplays.List().FirstOrDefault(d => d.Primary)),
            cv?.GetValue("ProductName") as string, cv?.GetValue("DisplayVersion") as string, cv?.GetValue("CurrentBuild") as string,
            cv?.GetValue("UBR") is int ubr ? ubr.ToString(CultureInfo.InvariantCulture) : null,
            kos ? appVersion : null, kos ? KosProfiles.Current : null, kos ? Try("KOS state", kosCheck)?.InPlace : null,
            [Environment.MachineName, Environment.UserName, Environment.UserDomainName]);
    }
}
