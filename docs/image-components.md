# The image's own changes (no NTLite)

Until Phase 4 the KOS base was a Windows ISO processed by hand with NTLite. The build now does that itself, from Microsoft's media:
`image/building/steps/install/02-image-components.ps1` and `steps/boot/05-setup-checks.ps1`, with the data in `data/image`
(`components.json`, `registry.json`, `autounattend.xml`). `image/building/ntlite.xml` is the preset that was actually applied to the last
NTLite base (26H2 26300.9457, three sessions); it is kept only as the reference this report and `ImageComponentsParityTests` compare against.

## How the parity was measured

The same KOS build (same commit, default options) was run on two bases: the last NTLite base and Microsoft's own 26H2 media
(26300.9974, made with `esd-to-base.ps1`). Both install images and boot.wim's Setup index were mounted read-only and compared:
provisioned apps, capabilities, optional features, packages, files, SystemApps, and reg exports of SOFTWARE, SYSTEM, the default user's
NTUSER.DAT and Setup's hives (`scripts/image-diff/`). A difference that only the NTLite base has is NTLite's work, or a cumulative-update
difference between the two builds; every preset item was matched to its real key and value from that diff.

## Values kept for parity that lower Windows' defaults

These come from the NTLite preset and were already in every KOS image; the build keeps them so a KOS install stays what it was. They
are listed so they can be reviewed as product decisions, not changed silently:

| Value (registry.json) | Effect |
|---|---|
| `Policies\System\EnableLUA` = 0 and the other UAC values (`ConsentPromptBehaviorAdmin` 0, `PromptOnSecureDesktop` 0, `EnableSecureUIAPaths` 0, `FilterAdministratorToken` 0, `EnableInstallerDetection` 0, `EnableVirtualization` 0) | UAC off in the image (KOS's own scripts decide at first sign-in; installed test VMs ended with UAC prompts on) |
| `RDP-Tcp\UserAuthentication` = 0 | Remote Desktop without Network Level Authentication (the RDP server is not enabled by KOS) |
| `Ole\AppCompat\RequireIntegrityActivationAuthenticationLevel` = 0 | DCOM activation hardening off |
| `PointAndPrint\RestrictDriverInstallationToAdministrators` = 0 | standard users may install printer drivers through Point and Print |
| `CI\Policy\VerifiedAndReputablePolicyState` = 0 | Smart App Control off |
| `Internet Settings\Zones\3\1806` = 0 (default user) | programs from the Internet zone start without the "open file" prompt |
| `Policies\Windows Defender\DisableAntiSpyware` = 1, `Windows Defender\Features\TamperProtection` = 0, Security Center notifications off, the `DefenderApiLogger` autologger off | only in a build with `defender=removed` (where Defender is deleted anyway); a `defender=disabled` build gets none of them |
| Setup's `LabConfig` (TPM, Secure Boot, CPU, RAM checks off) and `MoSetup\AllowUpgradesWithUnsupportedTPMOrCPU` | Windows Setup installs on PCs and VMs Windows 11's requirements turn away |

## What is reproduced

- **Provisioned apps** (26, `components.json` `appx`): the NTLite base had them removed; the build removes them with `Remove-AppxProvisionedPackage`.
- **Capabilities** (16 patterns): `Remove-WindowsCapability`; the language ones match any language (`Language.OCR~~~*`).
- **Optional features** (14): on or off as the preset had them; SmbDirect and TIFFIFilter with their payload removed (as in the NTLite base); Work Folders and the Remote Desktop client turned off in place of NTLite's component removals.
- **Registry values** (`registry.json`): every preset tweak with its real key, in SOFTWARE, SYSTEM, the default user's NTUSER.DAT and Setup's SYSTEM. `ImageComponentsParityTests` checks that each value equals the tweak's value in the preset.
- **Each user's first sign-in** (hive `USERLOGON`): the 7 values NTLite's `NTLRunUser.cmd` set for every user at first sign-in go into `Windows\KOS-user-defaults.reg`, which an Active Setup component (in `registry.json`) imports once per user. Four of them are under `HKCU\Software\Classes` (the classic context menu, the navigation pane), which lives in each user's UsrClass.dat: writing them into the default user's NTUSER.DAT had no effect (found in the first VM round).
- **The answer file** (`autounattend.xml`): KOS's own, with the preset's settings (OEM information, the hidden OOBE pages, no automatic activation, no Dynamic Update). It has no account, password or automatic sign-in (`check-release-iso.ps1`).

## What is not reproduced, and why

NTLite deleted the files and registrations of Windows components that have no supported removal (no package, capability or feature
behind them): App-V, BranchCache, Ease of Access themes, Enhanced Storage, File Server Resource Manager client, Windows Help, IAS, 32-bit
Internet Explorer, kernel debugging, MultiPoint, other themes, the 32-bit Remote Desktop client, Routing and Remote Access, Remote
Assistance, RemoteFX, the RDS port redirector, the support folder, System Restore, UE-V, Wallet, the default and theme wallpapers, Windows
To Go; and 12 system apps (SystemApps: Windows Hello setup, Eye Control, Edge DevTools client, Add Folder Suggestions, Assigned Access lock
app, Content Delivery Manager, Narrator quick start, People Experience Host, GPU eject dialog, Family Safety, barcode preview, SxS) and three
Feature Experience Packs. The build keeps them: deleting servicing-owned files breaks Windows Update and `sfc`, which KOS relies on. Their
effect is mostly covered by values the build does write (Content Delivery Manager's suggestions off, consumer features off). Each is listed
with its reason in `components.json` `notReproduced`. Also kept: boot.wim's Windows PE index (Setup boots its own index).

Some preset tweaks need nothing from the build (`components.json` `tweaksElsewhere`): the UScheduler entries are removed at first sign-in
by KOS's `TheKOS_reg.reg`, two Start values are already Microsoft's, and the per-app values of removed apps have nothing to apply to.

## Checked in new VMs (December 2026)

Every value, app, capability and feature was read back on installed systems (a readback job of the VM channel), on a VM from the
last NTLite ISO and on new VMs from this build:

- Apps, capabilities and features: as set, on every VM.
- Registry values: the same 14 differ on the NTLite VM and on the new ones, all changed after setup by KOS itself (the Basic security
  profile turns UAC back on; RunOnce sets UsoSvc to disabled; Windows rewrites DirectX's and Delivery Optimization's values), so a
  KOS install ends the same either way.
- The first-sign-in values: missing in the first round (written to the default user's NTUSER.DAT), read back correctly after the
  Active Setup change.
- Still different: `Autologger\Diagtrack-Listener\Start` is 1 after setup on the new image (0 on the NTLite one; the KOS state page
  shows it as drift), and Windows Setup shows Microsoft's newer setup pages (language, keyboard, disk) and pins the Store on the taskbar,
  as Microsoft's newer media do.
- Open, cause unknown: after a restart the "Welcome to TheKOS" sign-in notice ignored keys and clicks in three of the new VMs
  (one with default options); a hard reset of the VM cleared it.
- `defender=disabled`: Defender stays installed and on until Tamper Protection is turned off; then `Defender Enable-Disable.cmd off`
  writes its policies (real-time protection read off after a restart), `reapply` writes them again and `on` removes them. Not verified:
  that real-time protection comes back after `on` (it still read off right after, and there was no read after a restart). The
  Toolbox catalog's `defender` entry: `on` read back as set, `off` was refused ("not confirmed when read again: Partial"). The kept Defender quarantined RunOnce module 48 (its Defender-off block,
  `VirTool:Script/MassTampering.SB`); the build now cuts that block out of the module in such a build (`steps/install/42-defender-disabled.ps1`).
  It also quarantines `PowerRun.exe` (`HackTool:Win32/PowerRun`) at first sign-in, so the device-profile step fails (KOS code 211).
  Open: `defender=disabled` stays a non-default option until that is decided (antivirus exclusions for KOS's tools, or no PowerRun in that mode).

## Consequences

- `kos-expected.json` (what the Toolbox's KOS state page checks) now lists as removed components only the apps the build removes, plus
  the build's features; the NTLite-only removals are no longer expected, so a new install does not show them as drift.
- A base from Microsoft's media keeps Defender's files until `prepareiso.cmd` removes them in a `defender=removed` build, so
  `defender=disabled` can now be built and tested (no NTLite base had Defender any more).
- The ISO no longer carries NTLite's `NTLite.log` and preset file at its root.
