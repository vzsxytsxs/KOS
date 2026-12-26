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

## Preset values that lower Windows' defaults

These come from the NTLite preset and were already in every KOS image. Reviewed by the user on 2026-12-02: three are back on
(Windows' secure value, written explicitly so even an old base gets it), the others stay as they were:

| Value (registry.json) | Effect |
|---|---|
| `Policies\System\EnableLUA` = 0 and the other UAC values (`ConsentPromptBehaviorAdmin` 0, `PromptOnSecureDesktop` 0, `EnableSecureUIAPaths` 0, `FilterAdministratorToken` 0, `EnableInstallerDetection` 0, `EnableVirtualization` 0) | Kept. UAC is off in the image so RunOnce runs with full rights at the first sign-in; the security profile then writes it again: off in both Basic and Advanced (`Security Profile Basic-Advanced.cmd`). That script writes it, so `kos-expected.json` holds no UAC value. |
| `RDP-Tcp\UserAuthentication` | **Now 1**: Remote Desktop requires Network Level Authentication (the preset had 0) |
| `Ole\AppCompat\RequireIntegrityActivationAuthenticationLevel` | **Now 1**: DCOM activation hardening on (the preset had 0) |
| `PointAndPrint\RestrictDriverInstallationToAdministrators` | **Now 1**: only administrators install printer drivers through Point and Print (the preset had 0) |
| `CI\Policy\VerifiedAndReputablePolicyState` = 0 | Kept for now: Smart App Control off |
| `Internet Settings\Zones\3\1806` = 0 (default user) | Kept for now: programs from the Internet zone start without the "open file" prompt |
| `Policies\Windows Defender\DisableAntiSpyware` = 1, `Windows Defender\Features\TamperProtection` = 0, Security Center notifications off, the `DefenderApiLogger` autologger off | Defender is deleted from the image anyway (KOS always removes it) |
| Setup's `LabConfig` (TPM, Secure Boot, CPU, RAM checks off) and `MoSetup\AllowUpgradesWithUnsupportedTPMOrCPU` | Windows Setup installs on PCs and VMs Windows 11's requirements turn away |

## What is reproduced

- **Provisioned apps** (27, `components.json` `appx`): the NTLite base had 26 of them removed; the build removes them with `Remove-AppxProvisionedPackage`. The 27th is the Xbox Game Bar (`Microsoft.XboxGamingOverlay`), which only the build removes; the Store still installs it. `registry.json` points its `ms-gamebar:` and `ms-gamingoverlay:` links at `systray.exe` for every user, so Windows does not ask for an app, and the Toolbox, when it opens, gives them back if the Game Bar is installed or silences them again if it is gone.
- **Capabilities** (16 patterns): `Remove-WindowsCapability`; the language ones match any language (`Language.OCR~~~*`).
- **Optional features** (14): on or off as the preset had them; SmbDirect and TIFFIFilter with their payload removed (as in the NTLite base); Work Folders and the Remote Desktop client turned off in place of NTLite's component removals.
- **Servicing packages** (14 components, `components.json` `packages`): App-V, UE-V, BranchCache, the File Classification Infrastructure client, Windows Help, Windows Hello setup, the Edge DevTools client, Take a Test, MultiPoint, the 32-bit Remote Desktop client, Remote Assistance, RemoteFX, Remote Desktop USB redirection and the theme wallpapers are whole CBS packages. Microsoft's image hides them and lists the package that installed them under `Owners`, so DISM refuses to remove them; the build sets their `Visibility` to 1, deletes `Owners` (`Unlock-ImagePackages`, backup-mode registry writes) and removes them with `DISM /Remove-Package`, every version and language of each family. The servicing stack records them as removed, unlike NTLite's file deletions. Not verified: that a KOS image installs a later cumulative update (in the VM rounds of 2026-12 no KOS image did, including one from before this change). The build log names each package's former owner. As in the NTLite base, Windows Hello can't be set up on a KOS image (its setup app is one of these packages).
- **Registry values** (`registry.json`): every preset tweak with its real key, in SOFTWARE, SYSTEM, the default user's NTUSER.DAT and Setup's SYSTEM. `ImageComponentsParityTests` checks that each value equals the tweak's value in the preset.
- **Each user's first sign-in**: every later user gets what the first one gets. The image's `USERLOGON` values (the 7 NTLite's `NTLRunUser.cmd` set) plus the per-user state KOS's first-sign-in scripts leave (`kos-expected.json`'s HKCU values and absent keys, without `UserChoice`) are written into the default profile's NTUSER.DAT offline (`Set-DefaultProfileValues`; every key on the way is checked for registry links first), so a new profile starts with them. Only `HKCU\Software\Classes` (each user's UsrClass.dat, not part of the default profile) goes into `Windows\KOS-user-defaults.reg`, which an Active Setup component imports once per user. KOS Start's switch reaches every new profile through the default profile (`HKCU\Software\TheKOS\Start` `Enabled` = 1, from kos-expected.json). The Photo Viewer, Windows Notepad (`txtfilelegacy`), 7-Zip and KOS Video associations come from `DISM /Import-DefaultAppAssociations` (`data\image\default-app-associations.xml`). Windows still rewrites some values (theme, visual effects, search box, language bar) at a new user's first sign-in.
- **The answer file** (`autounattend.xml`): KOS's own, with the preset's settings (OEM information, the hidden OOBE pages, no automatic activation, no Dynamic Update). It has no account, password or automatic sign-in (`check-release-iso.ps1`).

## What is not reproduced, and why

NTLite deleted the files and registrations of Windows components that have no supported removal (no package, capability or feature
behind them; their files belong to larger packages that also carry parts Windows needs): Ease of Access themes, Enhanced Storage, IAS, kernel debugging (its packages also carry kd.dll and kdcom.dll, which every boot loads),
32-bit Internet Explorer, other themes, Routing and Remote Access, the support folder, System Restore, Wallet, the default wallpaper,
Windows To Go; and the system apps that are not packages of their own (SystemApps: Eye Control, Add Folder Suggestions, Assigned Access
lock app, Content Delivery Manager, Narrator quick start, People Experience Host, GPU eject dialog, Family Safety, barcode preview, SxS)
and the Feature Experience Packs. The build keeps them: deleting servicing-owned files breaks Windows Update and `sfc`, which KOS relies on. Their
effect is mostly covered by values the build does write (Content Delivery Manager's suggestions off, consumer features off). Each is listed
with its reason in `components.json` `notReproduced`. Also kept: boot.wim's Windows PE index (Setup boots its own index).

Some preset tweaks need nothing from the build (`components.json` `tweaksElsewhere`): the UScheduler entries are removed at first sign-in
by KOS's `TheKOS_reg.reg`, two Start values are already Microsoft's, and the per-app values of removed apps have nothing to apply to.

## Checked in new VMs (December 2026)

Every value, app, capability and feature was read back on installed systems (a readback job of the VM channel), on a VM from the
last NTLite ISO and on new VMs from this build:

- Apps, capabilities and features: as set, on every VM.
- Registry values: the same 14 differ on the NTLite VM and on the new ones, all changed after setup by KOS itself (the Basic security
  profile turned UAC back on then, which it no longer does since 2026-12-13; RunOnce sets UsoSvc to disabled; Windows rewrites DirectX's and Delivery Optimization's values), so a
  KOS install ends the same either way.
- The first-sign-in values: missing in the first round (written to the default user's NTUSER.DAT), read back correctly after the
  Active Setup change.
- `Autologger\Diagtrack-Listener\Start` was 1 after setup on the new image: DiagTrack still runs in the first session and writes 1 back
  when it stops. RunOnce module 42 now stops it before setting 0. The same stop-then-0 sequence, run by hand in a test VM, held across two
  restarts; module 42 itself has not yet run in a setup (final ISO round).
- Still different: Windows Setup shows Microsoft's newer setup pages (language, keyboard, disk) and pins the Store on the taskbar,
  as Microsoft's newer media do.
- After a restart the "Welcome to TheKOS" sign-in notice ignored keys and clicks in three of the new VMs (a hard reset cleared it).
  The notice is no longer in the image (`bin\2\legalnotice.reg` and its import removed; a first-boot assistant replaces it later).
- A build that kept Defender installed (an option tried in this phase) was dropped: the Defender it kept quarantined KOS's own RunOnce
  module 48 and `PowerRun.exe`. KOS always removes Defender (decision of 2026-12-02).

## Consequences

- `kos-expected.json` (what the Toolbox's KOS state page checks) now lists as removed components only the apps the build removes, plus
  the build's features; the NTLite-only removals are no longer expected, so a new install does not show them as drift.
- A base from Microsoft's media has Defender's files; `prepareiso.cmd` and RunOnce remove them, as they always did.
- The ISO no longer carries NTLite's `NTLite.log` and preset file at its root.
- **Known limitation (user decision, 2026-12-04): a KOS image doesn't take cumulative updates; update by installing a new KOS ISO.** In the
  VM rounds of December 2026 no KOS image installed one, including images from before the servicing-package change: Windows Update offers
  the cumulative update and its install fails (`0x80240022`; per update `0x800F0984` or `0x800F081F`). CBS.log names payloads the build
  deletes outside servicing: the inbox modem drivers of `steps\install\70-drivers.ps1` (DriverStore, `Windows\INF` and their WinSxS
  copies) and Defender's payloads (always removed, by decision). Keeping servicing intact would mean not deleting those files (a larger
  ISO) and removing Defender in a way servicing accepts; not done. `sfc` gives no new cannot-repair component compared with the image
  before this change.
