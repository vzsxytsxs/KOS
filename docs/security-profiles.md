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

Both profiles get the same debloat, the same privacy, service and performance tweaks, and the laptop/desktop profile. An unknown chassis gets the desktop options. Defender and SmartScreen are removed in both. Some anticheats, such as FACEIT and Vanguard, may refuse to run on Advanced. When going back from Advanced to Basic, the script restores the default firewall rules with `netsh advfirewall reset`, which also deletes rules created by programs.

The vulnerable driver blocklist is on in both profiles (`bin\2\TheKOS_reg.reg` sets `VulnerableDriverBlocklistEnable = 1`, as Windows does by default; older images set it to 0 for RW). Turning it off in the toolbox is a high-risk change that asks first.

The exception is the USB tweak applied on every logon (XHCI interrupt moderation, through RW). It is off in both profiles: RW is not in the image, and nothing starts at logon until the user turns on *USB interrupt moderation off* in the KOS Toolbox (a high-risk option that asks first). The RW driver is on Microsoft's vulnerable driver list, so the option installs the pinned `Rw.exe` and creates the sign-in task `\TheKOS\XhciImod` only while the vulnerable driver blocklist, Smart App Control, VBS and memory integrity are all off and their state can be read; `XHCI-IMOD-Interval.ps1` checks the same rules, and the file's SHA-256, at every sign-in, and does nothing unless the option wrote `HKLM\SOFTWARE\TheKOS\XhciImod = 1`. Turning the option off is done by the toolbox itself, without the script: it deletes the task and `Rw.exe` and writes `XhciImod = 0`. A PC installed before RW left the image still has `bin\3\rw\Rw.exe` and the old sign-in script, which treats a missing flag as on: there the option reads as on, and turning it off writes the 0 that the old script honours and deletes that `Rw.exe`.

Advanced turns CFG off system-wide. When going back to Basic, the script removes that override and Windows resumes its default. Games such as Valorant may stop working with CFG off.

## Security and compatibility warnings

The current configuration contains aggressive options. In all profiles, Microsoft Defender and SmartScreen are removed. In the Advanced profile, UAC, DEP, CFG, the hypervisor, other mitigations and VBS are also turned off (see [Security profiles](#security-profiles)). The Windows recovery environment (WinRE, with automatic startup repair) is kept, unless the ISO is generated with the `winre` extra.

These changes may:

- Increase exposure to malware and exploitation of vulnerabilities.
- Prevent the use of WSL2, Hyper-V, Sandbox and virtualization-based features.
- Cause incompatibility with anticheats, enterprise applications and Windows updates.
- Break Bluetooth, printing, sleep, restore, accessibility or specific devices.
- Leave `SFC`, `DISM` and normal Windows maintenance unable to restore removed components.

The preparation script preserves the original `Utilman.exe`. The toolbox offers replacing it with `cmd.exe` as an explicit option: when on, anyone with physical access can get a SYSTEM-privileged prompt on the sign-in screen. To go back to the original application, turn the option off.

KOS's tweaks focus on performance and compatibility. Today the image is built with Microsoft Defender and SmartScreen removed in every profile; that changes in the next phases (see the end of this page).

The Basic and Advanced profiles let you choose the protections during installation and change them later. An optional *game mode* and other installation choices are still planned.

## Decisions for the next phases

- Defender and SmartScreen will be installed but turned off by default, with a switch in the Toolbox; the builder will offer removing them as an irreversible option (`HKLM\SOFTWARE\TheKOS\DefenderMode` = `Disabled` or `Removed`).
- The RW driver has left the image (Phase 1): the Toolbox offers it as an opt-in, high-risk feature. One check (`RwDriver.Blocked`: blocklist, Smart App Control, VBS, HVCI, unreadable) gates it; `Rw.exe` is installed on demand from a pinned SHA-256 (`RwPackage`; the download URL is empty until it is verified, so the file is placed by hand in `%ProgramData%\TheKOS\Toolbox\RwDrop`).
- KOS Shell is off by default.
- High-risk changes (VBS and memory integrity, Windows Firewall to KOS Firewall, Windows Update off or paused, Defender, Utilman to cmd, CFG, mitigations, DEP) will ask for one confirmation.
