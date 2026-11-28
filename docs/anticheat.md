# Anti-cheat compatibility

Two things, both about the same question: *does this PC show something an anti-cheat may object to?*

- a **check** (read only, in KOS Toolbox: Home › System › *Anti-cheat compatibility*) that lists what it finds and what to do about it;
- a **switch** (machine-wide, Windows › Security › *Anti-cheat compatibility*) that makes KOS skip the features that could conflict.

It does **not** guarantee that any anti-cheat accepts this PC. Nothing here knows which game or anti-cheat you play, and no vendor publishes a list that this project could check against. Every statement below is either quoted from this project's own text (marked *project text*) or is a general caution that names no vendor (marked **GENERIC**: "kernel anti-cheats may refuse X", with no source in the project's text).

## The switch

`HKLM\SOFTWARE\TheKOS\AntiCheatCompat` (DWORD): `1` on, `0` off, absent = the security profile's default.

| | Basic | Advanced |
|---|---|---|
| Absent value | on | off |

The catalog entry (`anticheat-compat`, Windows › Security, group *Anti-cheat compatibility*) writes `1` / `0`. With the value absent it reads *Not configured* there; Home shows the effective state (*On (the Basic profile's default)*). An unreadable profile or registry counts as on (the cautious side, as the RW check treats what it can't read as blocked). The image sets nothing: the absent rule needs no image change. It needs no restart; KOS Governor reads it when its configuration loads and when gamemode turns on, so a change takes effect the next time gamemode turns on. It is a Normal-risk entry (no confirmation): turning it on only makes KOS do less.

### What it skips

When it is on, KOS Governor acts on the profile's settings without these (`AntiCheatPolicy.Effective`, read through one property of the engine); nothing is removed from the profile, and with the switch off they work again.

| Skipped | Where it is decided | Source of the claim |
|---|---|---|
| **RTSS control**: starting RTSS (*Keep RTSS running*), the on-screen display, the global and per-game frame limits and the limiter mode | `Engine.KeepRtss`, `Engine.SyncOsd`, `GamemodeSystem.Apply` | *project text*: `governor/README.md` ("RTSS hooks into the game to draw and limit, which some anti-cheats refuse"), `Rtss.cs`, the Governor window's RTSS text |
| **The thread director** as a whole: cores of their own for the game's threads, moving other programs off the game's cores, lowering other programs' Realtime priority | `Engine.Tick` (`Direct` / `_director.Stop`), `SampleInterrupts` | the isolation: *project text*, `governor/README.md` known limits ("A game whose anti-cheat refuses thread access gets no isolated threads") and `ThreadDirector.cs` ("an anti-cheat may protect them"). Moving or lowering **other** programs: **GENERIC**; the project's text ties it to no anti-cheat (the director is one feature with one gate, so these go with it) |
| **Gamemode's memory clean** | `Engine.Memory` | **GENERIC** for trimming other programs' memory around a running anti-cheat. *Project text*: `GamemodeSystem.IsAntiCheat` says emptying an anti-cheat's own memory can make it end the game; those processes were already always skipped |
| **The RW option** (*USB interrupt moderation off*): turning it on is refused with its own reason | `RwDriver.Blocked()` (the catalog entry, the installer of `Rw.exe` and the elevated process all ask it) | **GENERIC**: kernel anti-cheats may refuse a vulnerable driver. *Project text*: RW's driver is on Microsoft's vulnerable driver blocklist (`Txt.RwRiskNote`) |

The log says once, when it takes effect, what is skipped and that rules that only set a program's own priority or CPU sets still apply as configured.

### What it does not do

- It does not guarantee that any anti-cheat accepts the PC.
- It does not touch rules for a game's own priority, affinity or CPU sets (README: games get CPU sets "and anti-cheats accept it better"), *Game cores*, the power plan, service stops, efficiency mode, the standby purge, low-latency audio or the other gamemode changes.
- It does not close an RTSS you started yourself, and it does not unload an RW that is already installed: the pinned sign-in script (`bin\3\XHCI-IMOD-Interval.ps1`, hash-pinned) loads the driver at sign-in whatever the switch says. The check reports that (`rw-installed`; fix: turn *USB interrupt moderation off* off).
- It does not change a Windows protection (VBS, memory integrity, the driver blocklist, KOS Firewall, test signing): those are the user's own switches; the check lists them.
- It does not touch KOS Shell: its DLL goes into Explorer and some Windows programs, never into games (`DarkApps.cs`); the check reports it as information only.

## The check

`AntiCheatCompat.Check(reader)` (KosToolbox.Core; no WPF, no WMI/COM, no reflection JSON: the engine reaches it) reads through a small injectable `ISystemReader` and returns findings `{Id, Severity, Text, AppliesTo, Fix, Source, Generic}`. It never throws: what can't be read becomes an Info finding named `<id>-unknown`. Nothing is applied. In Toolbox it runs when Home opens (every time, Basic and Advanced alike) and when *Check again* is pressed.

**Installed anti-cheats** are found by their Windows services, as the VBS warning already did: Riot Vanguard (`vgc`, `vgk`) and FACEIT (`FACEIT`, `FACEITService`). Any other anti-cheat is **not seen**: with none of those two installed every finding is Info and applies to nothing ("No anti-cheat that KOS knows is installed"). The names in `GamemodeSystem.IsAntiCheat` are process-name prefixes, not service names, so they are not used for this.

**Severity.** *Info*: state worth knowing. *May block*: the project's text, or a stated general caution, says an anti-cheat may refuse it; only when an anti-cheat KOS knows is installed (and, for the VBS findings, only for the ones the project's text names). *Blocks*: a state the project knows stops one. Nothing in the project's text justifies Blocks yet, so no finding uses it.

| Id | What it reads | May block when | Source |
|---|---|---|---|
| `vbs-off` / `hvci-off` | VBS and memory integrity *running* (the same Windows query the RW check uses) | Vanguard or FACEIT installed: *project text*: Vanguard "can ask for memory integrity, which needs VBS (error VAN: RESTRICTION: 5)"; FACEIT "requires VBS and IOMMU on some accounts" / "asks for memory integrity only on some accounts" (`Txt.AntiCheat*`, the `vbs`/`hvci` catalog entries, `docs/security-profiles.md`). Fix: tweak `vbs` / `hvci` on |
| `blocklist-off` | `VulnerableDriverBlocklistEnable` = 0 | any anti-cheat installed | **GENERIC** (the blocklist itself is described by the `driver-blocklist` entry). Fix: tweak `driver-blocklist` on |
| `signing-off` | BCD `testsigning`, `nointegritychecks`, `loadoptions` containing `DISABLE_INTEGRITY_CHECKS` (needs administrator; otherwise `signing-unknown`) | any anti-cheat installed | **GENERIC**. Fix text only: KOS has no switch for it |
| `rw-installed` | the pinned `Rw.exe` or an old image's, or `XhciImod` = 1 | any anti-cheat installed | **GENERIC** (RW's driver is on the vulnerable driver blocklist: *project text*). Fix: tweak `xhci-imod` off |
| `rtss-running` | an `RTSS` process | any anti-cheat installed | *project text*: `governor/README.md`, `Rtss.cs` |
| `rtss-governor` | the Governor's active profile uses RTSS (keep running, on-screen display, limits, limiter mode) | the switch is off and an anti-cheat is installed (with the switch on it is an Info "skipped") | *project text*, as above |
| `director`, `clean-memory` | the Governor's active profile has the thread director / the memory clean on | the same | the director's isolation: *project text* (known limits, `ThreadDirector.cs`); the rest and the memory clean: **GENERIC** |
| `kos-firewall` | KOS Firewall is on | any anti-cheat installed | **GENERIC** for anti-cheats; *project text*: KOS Firewall "blocks everything its own rules do not allow: programs and services can lose network access until you allow them" |
| `kos-shell` | any KOS Shell switch (HKCU `Software\TheKOS\Shell`) | never (Info) | *project text*: `DarkApps.cs` ("No other process gets the DLL, games included") |
| `secure-boot-off` | `UEFISecureBootEnabled` is not 1 | never (Info) | **GENERIC**: nothing in the project's text says an anti-cheat requires it |
| `installed` / `none-installed` | the services above | never (Info) | `AntiCheats.Known` |

**Not checked: TPM.** There is no AOT-safe way to read it without WMI or the TPM Base Services, and nothing in the project's text says an anti-cheat needs it, so it is left out rather than guessed.

The Governor's config is read as `config.json` of the Governor folder (the same trust rule as the fan curve file: not a link, owned by SYSTEM or Administrators) and parsed with `JsonDocument`; only the active profile's `System` settings are looked at.
