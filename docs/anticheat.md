# Anti-cheat compatibility

Two things, both about the same question: *does this PC show something an anti-cheat may object to?*

- a **check** (read only, in KOS Toolbox: Home › *Anti-cheat compatibility*) that lists what it finds and what to do about it;
- a **switch** (machine-wide, Tweaks › Security › *Anti-cheat compatibility*) that makes KOS skip the features that could conflict.

It does **not** guarantee that any anti-cheat accepts this PC. Nothing here knows which game or anti-cheat you play; the project's own text names only two anti-cheats (Riot Vanguard and FACEIT) and what they can ask for. Every statement below is either quoted from this project's own text (marked *project text*) or is a general caution that names no vendor (marked **GENERIC**: "kernel anti-cheats may refuse X", with no source in the project's text), or, for the requirements checklist, is what the anti-cheat's official support page states (its URL is the source).

## The switch

`HKLM\SOFTWARE\TheKOS\AntiCheatCompat`. KOS reads it in one place (`AntiCheatCompat.IsOn`, and the same rule drives the catalog card and Home). Every case:

| The value | Basic | Advanced |
|---|---|---|
| absent (key or value) | on | off |
| DWORD `0` | off | off |
| DWORD `1` | on | on |
| any other DWORD (`2`, `-1`, ...) | on | on |
| present but not a DWORD (text `"1"` or `"0"`, QWORD, binary, multi-string) | on | on |

A value somebody wrote is never read like an absent one: the only way to turn the switch off is a DWORD `0` (or the toggle, which writes it). Only an absent value follows the profile.

**The profile.** `HKLM\SOFTWARE\TheKOS\Profile`: `basic` is Basic; any other text, a missing `Profile` value (KOS 4.0.0 or earlier, which behave like Advanced) or the old name `extreme` is parsed as **Advanced** (`KosProfiles.Parse`). That is different from a profile that **couldn't be read at all** (an exception reading the key): then the profile is unknown and an absent switch counts as **on**. The profile is read once per process (a profile change needs a restart).

**Failures.** `IsOn` fails closed: any exception while reading the value or the profile, whatever its type, counts as on. KOS Governor's state (`AntiCheatState`) does the same if its read throws (and logs a warning), so the engine's configuration reload never stops because of it, and a state that has never read the switch is on.

The catalog entry (`anticheat-compat`, Tweaks › Security, group *Anti-cheat compatibility*) shows the effective option (a small setting reads the value as above, so the card says *Enabled* or *Disabled*, not *Not configured*) and writes the explicit DWORD `1` / `0`. Home shows the same state with where it comes from (*On (the Basic profile's default)*). The image sets nothing: the absent rule needs no image change. It needs no restart; KOS Governor reads it when its configuration loads (a profile switch is a reload) and when gamemode turns on, so a change takes effect the next time either happens. It is a Normal-risk entry (no confirmation): turning it on only makes KOS do less.

### What it skips

When it is on, KOS Governor acts on the profile's settings without these (`AntiCheatPolicy.Effective`, kept by `AntiCheatState`, which the engine reads through one property); nothing is removed from the profile, and with the switch off they work again.

| Skipped | Where it is decided | Source of the claim |
|---|---|---|
| **RTSS control**: starting RTSS (*Keep RTSS running*), the on-screen display, the global and per-game frame limits and the limiter mode | `Engine.KeepRtss`, `Engine.SyncOsd`, `GamemodeSystem.Apply` | *project text*: `governor/README.md` ("RTSS hooks into the game to draw and limit, which some anti-cheats refuse"), `Rtss.cs`, the Governor window's RTSS text |
| **The thread director** as a whole: cores of their own for the game's threads, moving other programs off the game's cores, lowering other programs' Realtime priority | `Engine.Tick` (`Direct` / `_director.Stop`), `SampleInterrupts` | the isolation: *project text*, `governor/README.md` known limits ("A game whose anti-cheat refuses thread access gets no isolated threads") and `ThreadDirector.cs` ("an anti-cheat may protect them"). Moving or lowering **other** programs: **GENERIC**; the project's text ties it to no anti-cheat (the director is one feature with one gate, so these go with it) |
| **Gamemode's memory clean** | `Engine.Memory` | **GENERIC** for trimming other programs' memory around a running anti-cheat. *Project text*: `GamemodeSystem.IsAntiCheat` says emptying an anti-cheat's own memory can make it end the game; those processes were already always skipped |
| **The RW option** (*USB interrupt moderation off*): turning it on is refused with its own reason (an RW that is already installed keeps loading at sign-in until the option is turned off) | `RwDriver.Blocked()` (the catalog entry, the installer of `Rw.exe` and the elevated process all ask it) | **GENERIC**: kernel anti-cheats may refuse a vulnerable driver. *Project text*: RW's driver is on Microsoft's vulnerable driver blocklist (`Txt.RwRiskNote`) |

The log says once, when it takes effect, what is skipped and that rules that only set a program's own priority or CPU sets still apply as configured.

KOS Toolbox's BIOS page also reads it: with the switch on, the recommended value of VT-d and the IOMMU is *Auto* (or *Enabled*) instead of off, and one already on *Enabled* stays there. On or off, writing one of them off asks first.

### What it does not do

- It does not guarantee that any anti-cheat accepts the PC.
- It does not touch rules for a game's own priority, affinity or CPU sets (README: games get CPU sets "and anti-cheats accept it better"), *Game cores*, the power plan, service stops, efficiency mode, the standby purge, low-latency audio or the other gamemode changes.
- It does not close an RTSS you started yourself, and it does not unload an RW that is already installed: the pinned sign-in script (`bin\3\XHCI-IMOD-Interval.ps1`, hash-pinned) loads the driver at sign-in whatever the switch says. The check reports that (`rw-installed`; fix: turn *USB interrupt moderation off* off).
- It does not change a Windows protection (VBS, memory integrity, the driver blocklist, KOS Firewall, test signing): those are the user's own switches; the check lists them.
- It does not touch KOS Shell: its DLL goes into Explorer and Windows' own programs, never into a game (`DarkApps.cs`); the check reports it as information only.
- *Dark Open and Save in other programs too* is the one KOS Shell switch that loads the DLL into programs that aren't Windows' (when they show Windows' Open or Save window; never into the games KOS knows or anti-cheats, into nothing new while gamemode is on). It works with the switch on, by the user's decision, but the toolbox asks before turning it on: the question says the DLL is loaded into other programs and that some anti-cheat may object. Cancel changes nothing. A program that already has the DLL keeps it until it closes, also when gamemode or a protected game starts later.
- KOS Tasks opens no process to show it: the disk and network of each process, for an administrator, come from the system's list and from Windows' own network events. Its actions always leave an anti-cheat's processes alone (known by name; not one that runs from a user's own folder) and, with the switch on, games too ([tasks.md](tasks.md#what-it-can-do-to-a-process)).

## The check

`AntiCheatCompat.Check(reader)` (KosToolbox.Core; no WPF, no WMI/COM, no reflection JSON: the engine reaches it) reads through a small injectable `ISystemReader` and returns findings `{Id, Severity, Text, AppliesTo, Fix, Source, Generic}`. It never throws: what can't be read becomes an Info finding named `<id>-unknown`. Nothing is applied. In Toolbox it runs when Home opens (every time, Basic and Advanced alike) and when *Check again* is pressed.

**Installed anti-cheats** are found by their Windows services, as the VBS warning already did: Riot Vanguard (`vgc`, `vgk`) and FACEIT (`FACEIT`, `FACEITService`). Any other anti-cheat is **not seen**: with none of those two installed every finding is Info and applies to nothing ("No anti-cheat that KOS knows is installed"). The names in `GamemodeSystem.IsAntiCheat` are process-name prefixes, not service names, so they are not used for this.

**Severity.** *Info*: state worth knowing. *May block*: the project's text, or a stated general caution, says an anti-cheat may refuse it; only when an anti-cheat KOS knows is installed (and, for the VBS findings, only for the ones the project's text names). *Blocks*: a state the project knows stops one: only `requires-<name>`, when an installed anti-cheat's official pages require for everyone what this PC fails (see the checklist).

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
| `kos-shell` | any KOS Shell switch (HKCU `Software\TheKOS\Shell`) | never (Info) | *project text*: `DarkApps.cs` ("No game gets the DLL") |
| `kos-replay` | the Governor's instant replay is on (`Replay.Enabled` in its config), or on for a game (`AutoGamemode.PerGame[].Replay`) | never (Info) | *project text*: `KosReplay.exe` captures through Windows.Graphics.Capture and the GPU's encoder; nothing is put into a game |
| `kos-bar` | the taskbar widget is on (HKCU `Software\TheKOS\Bar`, `Enabled` = 1) | never (Info) | *project text*: `KosBar.exe` has windows of its own on the taskbar, started by the engine; from its own process it reads where the taskbar's buttons are and, on a Windows 10-style taskbar, resizes their window and the rebar that holds it; no KOS code is loaded into Explorer or a game for it (`BarHost.cs`, `shell/bar/KosBar.cpp`) |
| `kos-couch` | couch mode is on (HKCU `Software\TheKOS\Couch`, `Enabled` = 1, or 2: on only with a controller connected) | never (Info) | *project text*: `KosCouch.exe` is a window of its own, started by the engine without administrator rights; the engine reads the controllers through XInput and, for a DualShock 4 or a DualSense, their HID reports (nothing is written to a controller), and sends the buttons only to that window, and only while it is in front; to bring it in front the engine joins the input queue of the window in front (a game's, when one is open) for that one call, and does the same for its own quick panel when the logo button is held over a game (the overlay: the engine's window, which takes the focus and gives it back to the game); a game is started as the toolbox starts it, and closed only when asked (its windows are asked to close; its processes are ended only after *Force*, and only those Windows lets the signed-in user end themselves); no KOS code is loaded into a game for it (`CouchHost.cs`, `shell/couch/KosCouch.cpp`) |
| `secure-boot-off` | `UEFISecureBootEnabled` is not 1 | never (Info; who requires it is in the checklists) | Windows registry |
| `requires-riot-vanguard` / `requires-faceit` | the checklist below | **Blocks**, when that anti-cheat is installed and fails a line its official pages mark as required for everyone | the official pages below |
| `installed` / `none-installed` | the services above | never (Info) | `AntiCheats.Known` |

## The requirements checklist

`AntiCheatRequirements` (KosToolbox.Core) reads six platform items through the same reader and, for each known anti-cheat, lists what its **official** support pages state, with Pass / Fail / Unknown against this PC and what to change. Home shows *This PC* and one card per anti-cheat under *Anti-cheat requirements*. A line its pages don't mention is listed as "say nothing about", never as a requirement. Only Riot Vanguard and FACEIT are detected (by their services); the others are shown as "KOS doesn't detect whether it's installed". A failed line that is required for everyone becomes a Blocks finding (`requires-<name>`) only for an installed anti-cheat; a line required for some players stays in the checklist. Unknown is never a failure.

**What is read** (read only, no driver, no WMI; P/Invoke only, so AOT-safe):

| Item | How | Needs administrator |
|---|---|---|
| TPM 2.0 | TPM Base Services `Tbsi_GetDeviceInfo` (version 2.0; not found = no TPM Windows can use: absent or off in the BIOS). Ownership isn't read (that needs WMI `Win32_Tpm` as administrator) | no |
| Secure Boot | `HKLM\SYSTEM\CurrentControlSet\Control\SecureBoot\State\UEFISecureBootEnabled` = 1 | no |
| Secure Boot 2023 certificate | the `db` UEFI variable (`{d719b2cb-...}`) searched for *Windows UEFI CA 2023* (detail: *Microsoft UEFI CA 2023*, *Microsoft Option ROM UEFI CA 2023*, and *Microsoft Corporation KEK 2K CA 2023* in `KEK`). Without administrator (no `SeSystemEnvironmentPrivilege`): `...\SecureBoot\Servicing` `UEFICA2023Status` = `Updated` (the value Microsoft says to use), else `WindowsUEFICA2023Capable` (1 or 2 = in db, 0 = not), else unknown | the db: yes; the registry fallback: no |
| VBS, memory integrity | the isolation query the RW check uses | VBS off is reported only to an administrator |
| IOMMU | the firmware's ACPI tables (`EnumSystemFirmwareTables`): `DMAR` (Intel VT-d) or `IVRS` (AMD-Vi), or Kernel DMA protection on (`NtQuerySystemInformation` class 202) | no |

**What each anti-cheat's official pages say** (read 2026-12-07; the URLs are in `AntiCheatRequirements.Known`):

| Anti-cheat | Required | Required for some | Not stated | Source |
|---|---|---|---|---|
| Riot Vanguard | TPM 2.0 (VAN 9001), Secure Boot (VAN 9003) | VBS (VAN 9005), memory integrity and IOMMU (VAN:RESTRICTION) | 2023 certificate. Riot: Kernel DMA protection is *not* a requirement | support.riotgames.com |
| FACEIT | TPM 2.0, Secure Boot (all players from 25 Nov 2025), the 2023 certificates ("Enabling Secure Boot") | IOMMU and VBS (a share of players), memory integrity | — | support.faceit.com |
| Ricochet (Call of Duty) | TPM 2.0, Secure Boot (Black Ops 7) | — | the rest | support.activision.com |
| EA Javelin (Battlefield 6) | Secure Boot | — | the rest | ea.com |
| BattlEye | — | — | all (its FAQ: Kernel-mode Hardware-enforced Stack Protection stops its driver; test signing unsupported) | battleye.com |
| Easy Anti-Cheat, ESEA, nProtect GameGuard | — | — | all (no official statement could be read) | — |

These pages change: re-read them when a vendor announces a new requirement, and keep only what they state.

The Governor's config is read as `config.json` of the Governor folder (the same trust rule as the fan curve file: not a link, owned by SYSTEM or Administrators) and parsed with `JsonDocument`; only the active profile's `System` settings are looked at.
