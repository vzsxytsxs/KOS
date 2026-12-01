# Security profiles

Moved from the KOS-W11 README. Decisions that changed in the monorepo are listed at the end.

## Security profiles

At the start of `RunOnce.cmd`, KOS asks for the security profile. With no answer within 30 seconds, **Basic** is used. The chosen profile is stored in `HKLM\SOFTWARE\TheKOS\Profile`, and to change it later just run `Setup\3-Support\Windows Features\Security Profile Basic-Advanced.cmd` (asks for administrator; argument `basic` or `advanced` for silent mode) and restart. Older installations with the value `extreme` are still accepted.

| | Basic (default) | Advanced |
|---|---|---|
| UAC (and `luafv` file virtualization) | on, Windows default values | off |
| DEP (`bcdedit nx`) | `OptIn` (default) | `AlwaysOff` |
| Control Flow Guard (CFG) | Windows default | off for the system |
| Spectre/Meltdown mitigations (`FeatureSettingsOverride`) | on (`FeatureSettingsOverride` 0, mask 3, the documented values) | off on Intel processors |
| Per-process mitigations (`MitigationOptions` of `dwm`, `lsass`, `csrss`, `svchost` and others) | default | off |
| VBS and memory integrity (HVCI), Credential Guard | as Windows leaves them at OOBE (on compatible hardware it usually turns memory integrity on) | off (also `vsmlaunchtype Off`) |
| Hypervisor (`hypervisorlaunchtype`) | `Auto` | `Off` |
| Driver DMA remapping (`DmaRemappingCompatible`) | driver values | 0; the originals are kept in `HKLM\SOFTWARE\TheKOS\ProfileBackup\DmaRemapping` for Basic to restore |
| Firewall rules | Windows' own, plus KOS's telemetry blocks | deleted (the firewall stays on) |
| Anti-cheat compatibility switch (`HKLM\SOFTWARE\TheKOS\AntiCheatCompat`, absent in both) | **on**: KOS Governor skips its RTSS control, the thread director and the memory clean, and the RW option is refused | **off**: they work as configured |

Both profiles get the same debloat, the same privacy, service and performance tweaks, and the laptop/desktop profile. An unknown chassis gets the desktop options. Microsoft Defender and SmartScreen are off in both (see [Microsoft Defender and SmartScreen](#microsoft-defender-and-smartscreen)). Some anticheats, such as FACEIT and Vanguard, may refuse to run on Advanced. When going back from Advanced to Basic, the script restores the default firewall rules with `netsh advfirewall reset`, which also deletes rules created by programs.

Anti-cheat compatibility has no value in the image: with the value absent the profile decides (the table), and a value written in Toolbox (Windows › Security) wins. The Toolbox's Home also shows a read-only check of what may bother an anti-cheat, in both profiles. What the switch skips, each finding of the check and where its claim comes from: [Anti-cheat compatibility](anticheat.md).

The vulnerable driver blocklist is on in both profiles (`bin\2\TheKOS_reg.reg` sets `VulnerableDriverBlocklistEnable = 1`, as Windows does by default; older images set it to 0 for RW). Turning it off in the toolbox is a high-risk change that asks first.

The exception is the USB tweak applied on every logon (XHCI interrupt moderation, through RW). It is off in both profiles: RW is not in the image, and nothing starts at logon until the user turns on *USB interrupt moderation off* in the KOS Toolbox (a high-risk option that asks first). The RW driver is on Microsoft's vulnerable driver list, so the option installs the pinned `Rw.exe` and creates the sign-in task `\TheKOS\XhciImod` only while the vulnerable driver blocklist, Smart App Control, VBS and memory integrity are all off and their state can be read; `XHCI-IMOD-Interval.ps1` checks the same rules, and the file's SHA-256, at every sign-in, and does nothing unless the option wrote `HKLM\SOFTWARE\TheKOS\XhciImod = 1`. Turning the option off is done by the toolbox itself, without the script: it deletes the task and `Rw.exe` and writes `XhciImod = 0`. A PC installed before RW left the image still has `bin\3\rw\Rw.exe` and the old sign-in script, which treats a missing flag as on: there the option reads as on, and turning it off writes the 0 that the old script honours and deletes that `Rw.exe`.

Advanced turns CFG off system-wide. When going back to Basic, the script removes that override and Windows resumes its default. Games such as Valorant may stop working with CFG off.

## Security and compatibility warnings

The current configuration contains aggressive options. In all profiles, Microsoft Defender and SmartScreen are off, and in the images built so far they are also removed (see [Microsoft Defender and SmartScreen](#microsoft-defender-and-smartscreen)). In the Advanced profile, UAC, DEP, CFG, the hypervisor, other mitigations and VBS are also turned off (see [Security profiles](#security-profiles)). The Windows recovery environment (WinRE, with automatic startup repair) is kept, unless the ISO is generated with the `winre` extra.

These changes may:

- Increase exposure to malware and exploitation of vulnerabilities.
- Prevent the use of WSL2, Hyper-V, Sandbox and virtualization-based features.
- Cause incompatibility with anticheats, enterprise applications and Windows updates.
- Break Bluetooth, printing, sleep, restore, accessibility or specific devices.
- Leave `SFC`, `DISM` and normal Windows maintenance unable to restore removed components.

The preparation script preserves the original `Utilman.exe`. The toolbox offers replacing it with `cmd.exe` as an explicit option: when on, anyone with physical access can get a SYSTEM-privileged prompt on the sign-in screen. To go back to the original application, turn the option off.

KOS's tweaks focus on performance and compatibility. By default the image is built with Microsoft Defender removed in every profile (mode `Removed`). KOS Builder's *Defender and SmartScreen in the image* option (`build.ps1 -Options defender=disabled`) builds one that keeps it installed but off (mode `Disabled`). `Disabled` is the product default on paper, but it stays an option until a test install proves it: a fresh install has Tamper Protection on, so Defender stays on until you turn Tamper Protection off in Windows Security (decision recorded 2026-12-01). The Toolbox handles both modes (see below).

## Microsoft Defender and SmartScreen

This is a fixed product decision: the builder offers two modes, recorded in `HKLM\SOFTWARE\TheKOS\DefenderMode`.

| Mode | What the image has | What the Toolbox does |
|---|---|---|
| `Disabled` (the default) | Defender is installed and off: the policies of the KOS setup are written and its services are disabled. | The *Microsoft Defender and SmartScreen* control (Windows › Security) reads the real state (the policies and the `WinDefend` start value) and turns it on or off through the pinned script `Setup\3-Support\Windows Features\Defender Enable-Disable.cmd`. It is a **high-risk** change: turning it off shows one confirmation. |
| `Removed` | Defender's services and components are gone (irreversible). | The control is unavailable and says why. |

In a default build, RunOnce (module `44-defender-services`) deletes Defender's service keys and writes `Removed`, and `prepareiso.cmd` deletes its files and the Windows Security app. A `defender=disabled` build writes `Disabled` into the image: `prepareiso.cmd` keeps Defender's files and Windows Security (where Tamper Protection is turned off), and the module skips the removal and runs `Defender Enable-Disable.cmd off`. With Tamper Protection on (a fresh install) the script refuses: Defender stays on, `runonce.log` has a WARN with code 214, `DefenderOff=1` is recorded, and the sign-in hook turns Defender off at the first sign-in after Tamper Protection is turned off. Module `48-defender-policy` leaves out its Defender policies (off, allow every threat, no cloud reporting) in such a build: they suit only a removed Defender, and the script's `on` would not remove them. Such a build also keeps SmartScreen's scheduled task (module `58`) and Windows Security's tray icon (module `80`); the one Defender value `TheKOS_reg.reg` still sets in every build is `Reporting\DisableGenericReports` (reports only, not protection). SmartScreen follows the Defender mode (one switch in the script and the Toolbox). An image from before the marker counts as `Disabled` only when its `WinDefend` service key **and** its engine (`MsMpEng.exe`) are on disk; a leftover key without the files is a removed Defender. Only a `REG_SZ` of exactly `Disabled` or `Removed` is a marker (the Toolbox and the script read it the same way).

Two things can undo "off", and both are handled:

- **Tamper Protection.** While it is on, Windows reverts changes to Defender's settings. The control refuses *off* unless `TamperProtection` is an explicit `REG_DWORD` 4 or 0: on (5), absent, unreadable, another type or any other value counts as on, and it tells you to turn it off in Windows Security first. The script uses the same rule, also at the sign-in hook, and exits with code 4 without changing anything.
- **Windows Update and Defender platform updates** can re-enable the services or remove the policies. While the control is left *off* (`DefenderOff = 1`), `startuptweaks.cmd` runs the script with `reapply` at every sign-in and turns it off again. It does nothing in `Removed` mode, with Tamper Protection on or unknown, or when the control is on, and it never raises a UAC prompt: the sign-in task runs for every user, so the call is made only when already elevated (`fltmc`) and the script itself exits quietly when it is not.

What is **not** verified: the script was exercised in a test VM at registry level only (that image has the `WinDefend` key but no Defender files: `MsMpEng.exe` is absent and the service cannot start), never against a real, running Defender; nor was the sign-in hook run at a real logon, or Tamper Protection set by Windows itself. See the Phase 2 report.
The KOS state page treats Defender like this: while Defender is installed (mode `Disabled`) every Defender, SmartScreen and Defender-service item (values, keys, tasks, snapshot differences) is shown but not offered, and the elevated side refuses it too; the mode marker and `DefenderOff` are never written by the check in any mode. Only the *Microsoft Defender and SmartScreen* entry changes them, because it is the one that checks Tamper Protection and asks first. On an image where Defender was removed (`Removed`) its values are plain list values, offered as before. Restoring a service snapshot or turning a Defender service off in the Startup page asks the same confirmation.

The Basic and Advanced profiles let you choose the protections during installation and change them later. An optional *game mode* and other installation choices are still planned.

## Decisions for the next phases

- Defender and SmartScreen: installed but off by default, with a switch in the Toolbox; the builder offers removing them as an irreversible option (`HKLM\SOFTWARE\TheKOS\DefenderMode` = `Disabled` or `Removed`). The marker, the script and the Toolbox control exist since Phase 2; KOS Builder's option since Phase 4 (still not the default: see above).
- The RW driver has left the image (Phase 1): the Toolbox offers it as an opt-in, high-risk feature. One check (`RwDriver.Blocked`: blocklist, Smart App Control, VBS, HVCI, unreadable) gates it; `Rw.exe` is installed on demand from a pinned SHA-256 (`RwPackage`; the download URL is empty until it is verified, so the file is placed by hand in `%ProgramData%\TheKOS\Toolbox\RwDrop`).
- KOS Shell is off by default.
- High-risk changes (VBS and memory integrity, Windows Firewall to KOS Firewall, Windows Update off or paused, Defender, Utilman to cmd, CFG, mitigations, DEP) will ask for one confirmation.
