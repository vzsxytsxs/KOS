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

The exception is the USB tweak applied on every logon (XHCI interrupt moderation, through RW). The RW driver is on Microsoft's vulnerable driver list, so `XHCI-IMOD-Interval.ps1` doesn't start RW while the list is on, while VBS or memory integrity runs, while the Device Guard state can't be read, or when the KOS Toolbox option *USB interrupt moderation off* wrote `HKLM\SOFTWARE\TheKOS\XhciImod = 0`. On Basic, on hardware where Windows turns VBS or memory integrity on, the tweak is left out.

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
- The RW driver is leaving the image: the Toolbox will offer it as an opt-in feature that downloads it on demand after a central check (blocklist, Smart App Control, VBS, HVCI).
- KOS Shell is off by default.
- High-risk changes (VBS and memory integrity, Windows Firewall to KOS Firewall, Windows Update off or paused, Defender, Utilman to cmd, CFG, mitigations, DEP) will ask for one confirmation.
