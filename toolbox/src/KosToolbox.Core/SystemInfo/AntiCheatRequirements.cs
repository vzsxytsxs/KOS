using System.Text;
using KosToolbox.Core.Text;

namespace KosToolbox.Core.SystemInfo;

/// <summary>The platform protections anti-cheats ask for.</summary>
public enum PlatformItem { Tpm2, SecureBoot, Ca2023, Vbs, Hvci, Iommu }

/// <summary>What an anti-cheat's official support pages say about an item: required for everyone, or only for some players, cases or modes.</summary>
public enum Requirement { Required, RequiredForSome }

public enum CheckResult { Pass, Fail, Unknown }

/// <summary>One item as this PC shows it: <see cref="Ok"/> null when it couldn't be read; <see cref="Detail"/> is what was read, in words.</summary>
public sealed record PlatformCheck(PlatformItem Item, bool? Ok, string Detail);

/// <summary>One line of an anti-cheat's checklist. <see cref="Source"/>: the official page that states the requirement.</summary>
public sealed record ChecklistItem(PlatformItem Item, Requirement Need, CheckResult Result, string Source);

/// <summary>
/// An anti-cheat's checklist. <see cref="Installed"/>: null when KOS doesn't detect it (only Riot Vanguard and FACEIT are found, by their services).
/// <see cref="NotStated"/>: the items its official pages say nothing about (never guessed). <see cref="Note"/>: something else its pages say, or null.
/// </summary>
public sealed record AntiCheatChecklist(string Name, bool? Installed, IReadOnlyList<ChecklistItem> Items, IReadOnlyList<PlatformItem> NotStated, string? Note, string? NoteSource);

/// <summary>
/// What each known anti-cheat requires or checks, as its official support pages state it (read 2026-12-07; docs/anticheat.md lists the pages), evaluated against
/// what this PC shows. Read only, no kernel driver, no WMI: TPM through TPM Base Services, Secure Boot and the 2023 certificates through the registry and the
/// UEFI variables (db and KEK need administrator), VBS and memory integrity through the isolation query, IOMMU through the firmware's ACPI tables and the
/// Kernel DMA protection query.
/// </summary>
public static class AntiCheatRequirements
{
    // Official pages. Riot's old support-valorant links redirect to support.riotgames.com.
    const string Riot = "https://support.riotgames.com/en-us/riot/", Faceit = "https://support.faceit.com/hc/en-us/articles/",
        CodTpm = "https://support.activision.com/tpm", Bo7 = "https://support.activision.com/black-ops-7/articles/pc-system-requirements-for-black-ops-7";

    static readonly (string Name, string? Service, (PlatformItem Item, Requirement Need, string Source)[] Needs, string? Note, string? NoteSource)[] Known =
    {
        (AntiCheats.Vanguard, AntiCheats.Vanguard, new[]
        {
            (PlatformItem.Tpm2, Requirement.Required, Riot + "client/error-van-9001"),
            (PlatformItem.SecureBoot, Requirement.Required, Riot + "client/error-van-9003"),
            (PlatformItem.Vbs, Requirement.RequiredForSome, Riot + "client/error-van-9005"),
            (PlatformItem.Hvci, Requirement.RequiredForSome, Riot + "support-tools/enable-memory-integrity; " + Riot + "penalties/error-van-restriction"),
            (PlatformItem.Iommu, Requirement.RequiredForSome, Riot + "support-tools/enabling-iommu"),
        }, Txt.AcReqVanguardNote, Riot + "support-tools/enabling-iommu; " + Riot + "penalties/error-van-restriction"),
        (AntiCheats.Faceit, AntiCheats.Faceit, new[]
        {
            (PlatformItem.Tpm2, Requirement.Required, Faceit + "23117375791772"),
            (PlatformItem.SecureBoot, Requirement.Required, Faceit + "4406281700370-Enabling-Secure-Boot"),
            (PlatformItem.Ca2023, Requirement.Required, Faceit + "4406281700370-Enabling-Secure-Boot"),
            (PlatformItem.Vbs, Requirement.RequiredForSome, Faceit + "23117181142556"),
            (PlatformItem.Hvci, Requirement.RequiredForSome, Faceit + "8546882512284"),
            (PlatformItem.Iommu, Requirement.RequiredForSome, Faceit + "22851956652956"),
        }, Txt.AcReqFaceitNote, Faceit + "22851956652956"),
        (Txt.AcReqRicochet, null, new[]
        {
            (PlatformItem.Tpm2, Requirement.Required, Bo7 + "; " + CodTpm),
            (PlatformItem.SecureBoot, Requirement.Required, Bo7 + "; " + CodTpm),
        }, Txt.AcReqRicochetNote, CodTpm),
        (Txt.AcReqJavelin, null, new[]
        {
            (PlatformItem.SecureBoot, Requirement.Required, "https://www.ea.com/en/games/battlefield/battlefield-6/news/secure-boot-information"),
        }, null, null),
        (Txt.AcReqBattlEye, null, Array.Empty<(PlatformItem, Requirement, string)>(), Txt.AcReqBattlEyeNote, "https://www.battleye.com/support/faq/"),
        (Txt.AcReqEac, null, Array.Empty<(PlatformItem, Requirement, string)>(), Txt.AcReqEacNote, null),
        (Txt.AcReqEsea, null, Array.Empty<(PlatformItem, Requirement, string)>(), Txt.AcReqEseaNote, null),
        (Txt.AcReqGameGuard, null, Array.Empty<(PlatformItem, Requirement, string)>(), null, "https://gameguardfaq.nprotect.com/eng/index.html"),
    };

    /// <summary>Every known anti-cheat's checklist against <paramref name="pc"/>; <paramref name="installed"/> are the ones KOS found (<see cref="AntiCheats.Installed(Func{string, bool})"/>).</summary>
    public static IReadOnlyList<AntiCheatChecklist> Evaluate(IReadOnlyList<PlatformCheck> pc, IReadOnlyList<string> installed) => Known.Select(k =>
    {
        var items = k.Needs.Select(n => new ChecklistItem(n.Item, n.Need, Result(pc, n.Item), n.Source)).ToList();
        var notStated = Enum.GetValues<PlatformItem>().Where(i => k.Needs.All(n => n.Item != i)).ToList();
        return new AntiCheatChecklist(k.Name, k.Service is null ? null : installed.Contains(k.Service), items, notStated, k.Note, k.NoteSource);
    }).ToList();

    static CheckResult Result(IReadOnlyList<PlatformCheck> pc, PlatformItem item) =>
        pc.FirstOrDefault(p => p.Item == item)?.Ok switch { true => CheckResult.Pass, false => CheckResult.Fail, _ => CheckResult.Unknown };

    // ---------- reading the platform ----------

    public const string SecureBootState = @"SYSTEM\CurrentControlSet\Control\SecureBoot\State", Servicing = @"SYSTEM\CurrentControlSet\Control\SecureBoot\Servicing",
        DbGuid = "{d719b2cb-3d3a-4596-a3bc-dad00e67656f}", GlobalGuid = "{8BE4DF61-93CA-11D2-AA0D-00E098032B8C}";

    /// <summary>The certificate names as Microsoft lists them (the subject's common name, stored as plain ASCII in the certificate).</summary>
    public const string WindowsCa2023 = "Windows UEFI CA 2023", UefiCa2023 = "Microsoft UEFI CA 2023", OptionRomCa2023 = "Microsoft Option ROM UEFI CA 2023", Kek2023 = "Microsoft Corporation KEK 2K CA 2023";

    /// <summary>Reads every item. Never throws: an item that can't be read is Ok null with the reason.</summary>
    public static IReadOnlyList<PlatformCheck> Read(ISystemReader r)
    {
        PlatformCheck Guard(PlatformItem item, Func<PlatformCheck> read)
        {
            try { return read(); }
            catch (Exception ex) { return new(item, null, Txt.AcReqNotRead(ex.Message)); }
        }
        return new[]
        {
            Guard(PlatformItem.Tpm2, () => r.TpmVersion() switch
            {
                2 => new(PlatformItem.Tpm2, true, Txt.AcReqTpm20),
                0 => new(PlatformItem.Tpm2, false, Txt.AcReqTpmNone),
                var v => new(PlatformItem.Tpm2, false, Txt.AcReqTpmOther(v)),
            }),
            Guard(PlatformItem.SecureBoot, () => r.MachineDword(SecureBootState, "UEFISecureBootEnabled") switch
            {
                1 => new(PlatformItem.SecureBoot, true, Txt.AcReqSecureBootOn),
                0 => new(PlatformItem.SecureBoot, false, Txt.AcReqSecureBootOff),
                _ => new(PlatformItem.SecureBoot, false, Txt.AcReqSecureBootNone),
            }),
            Guard(PlatformItem.Ca2023, () => Ca2023(r)),
            Guard(PlatformItem.Vbs, () => r.IsolationFlags() is { } f
                ? new(PlatformItem.Vbs, (f & 1) != 0, (f & 1) != 0 ? Txt.AcReqRunning : Txt.AcReqNotRunning)
                : new(PlatformItem.Vbs, null, Txt.AntiCheatIsolationUnknown)),
            Guard(PlatformItem.Hvci, () => r.IsolationFlags() is { } f
                ? new(PlatformItem.Hvci, (f & 2) != 0, (f & 2) != 0 ? Txt.AcReqRunning : Txt.AcReqNotRunning)
                : new(PlatformItem.Hvci, null, Txt.AntiCheatIsolationUnknown)),
            Guard(PlatformItem.Iommu, () => Iommu(r)),
        };
    }

    /// <summary>
    /// The Windows UEFI CA 2023 in the Secure Boot database. The db itself when it can be read (administrator); else Windows' own servicing values:
    /// UEFICA2023Status "Updated" = done; else WindowsUEFICA2023Capable 1 or 2 = in the db, 0 = not; anything else unknown.
    /// </summary>
    static PlatformCheck Ca2023(ISystemReader r)
    {
        string? why = null;
        byte[]? db = null;
        try { db = r.UefiVariable("db", DbGuid) ?? Array.Empty<byte>(); }
        catch (Exception ex) { why = ex.Message; }
        if (db is not null)
        {
            string? kek;
            try { kek = r.UefiVariable("KEK", GlobalGuid) is { } k ? Yes(Has(k, Kek2023)) : Txt.AcReqNo; }
            catch (Exception ex) { kek = Txt.AcReqNotRead(ex.Message); }
            return new(PlatformItem.Ca2023, Has(db, WindowsCa2023), Txt.AcReqCertsFromDb(Yes(Has(db, WindowsCa2023)), Yes(Has(db, UefiCa2023)), Yes(Has(db, OptionRomCa2023)), kek));
        }
        var capable = r.MachineDword(Servicing, "WindowsUEFICA2023Capable");
        var status = r.MachineRaw(Servicing, "UEFICA2023Status") as string;
        // Microsoft: UEFICA2023Status is the value to use, WindowsUEFICA2023Capable is for reference.
        bool? ok = status == "Updated" ? true : capable switch { 1 or 2 => true, 0 => false, _ => null };
        return new(PlatformItem.Ca2023, ok, Txt.AcReqCertsFromRegistry(capable, status, why ?? ""));
    }

    static PlatformCheck Iommu(ISystemReader r)
    {
        var tables = r.AcpiTables();
        // DMAR (Intel VT-d) or IVRS (AMD-Vi): the firmware publishes them only with the IOMMU on.
        var table = tables.FirstOrDefault(t => t is "DMAR" or "IVRS");
        bool? dma;
        try { dma = r.KernelDmaProtection(); } catch (Exception) { dma = null; }
        return new(PlatformItem.Iommu, table is not null || dma == true, Txt.AcReqIommu(table, dma));
    }

    static string Yes(bool b) => b ? Txt.AcReqYes : Txt.AcReqNo;

    /// <summary>Whether <paramref name="name"/> appears as ASCII in <paramref name="data"/> (a certificate's common name is stored that way).</summary>
    internal static bool Has(byte[] data, string name) => data.AsSpan().IndexOf(Encoding.ASCII.GetBytes(name)) >= 0;
}
