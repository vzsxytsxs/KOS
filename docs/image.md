# The KOS image

The scripts, presets and checks of the KOS Windows build live in `image/` (formerly the KOS-W11 repository). This page is that README, updated for the monorepo.

KOS-W11 is an experimental, community-driven project based on Windows 11, aimed at performance, low latency, privacy and customization. The repository holds the image build preset, post-install scripts, system tweaks, diagnostic utilities and support resources.

> [!WARNING]
> This project makes deep modifications to Windows, including removing components and changing services, policies, devices and security mechanisms. It is recommended only for experienced users, test machines and environments where data loss or incompatibilities can be recovered from. Do not use it on a production machine without reviewing the scripts and keeping a full backup.

## Project status

- Current development base: **Windows 11 Pro 26H2 x64 (en-US)**, always on the latest build available when the ISO is generated.
- Identification present after installation: **KOS-W11 4.0.0**.
- The project is under development and the build process is not yet fully automated.

KOS-W11 is not affiliated with, endorsed by or maintained by Microsoft.

## Goals

- Reduce processes and components considered unnecessary for the project's usage profile.
- Offer tweaks for gaming, latency, power, networking and responsiveness.
- Automate the initial setup and the installation of essential components.
- Centralize diagnostic, maintenance and support tools.
- Let advanced users study and customize their own Windows image.

## Main features

- The image's own changes (`data/image`: apps, capabilities, features, registry values and the answer file), applied by the build; `building/ntlite.xml` is kept only as the reference of the parity report (`docs/image-components.md`).
- Post-install script that runs on first logon.
- Registry, services, BCD, power, network and interface tweaks.
- Separate settings for AMD, Intel and NVIDIA GPUs.
- Browser installation and configuration.
- Power plans and optional experimental tweaks.
- Tools for diagnostics, cleanup, drivers and monitoring.
- Support scripts to restore specific services and features.

## Layout

```text
image/
|- building/   build.cmd -> build.ps1, steps/{install,boot,extras}, ntlite.xml, prepareiso.cmd, Generate-KosExpected.ps1
|- src/        files copied into the Windows image
|  |- ProgramData/TheKOS/  Setup/ (menu: installers, drivers, support, tweaks, cleanup), bin/ (post-setup scripts)
|  `- Windows/             RunOnce.cmd and files integrated into the system
`- tests/      verify-iso.ps1 and the check-kos-*.ps1 scripts
```

The third-party programs of the image (7-Zip, ViVeTool, superUser, DevManView, DeviceCleanupCmd, Microsoft Edit, PresentMon, NVIDIA Profile Inspector and Radeon Software Slimmer) are **not in Git**: they are listed in `manifests/dependencies.json` (see [THIRD-PARTY.md](../THIRD-PARTY.md), which also says what left the image and why) and `scripts/restore-dependencies.ps1 -Download` fetches them from their vendors into `image/` (DeviceCleanupCmd is placed by hand: [building.md](building.md), step 0). The scripts, KOS Setup and KOS Toolbox run what only TrustedInstaller may change through superUser (`%SystemRoot%\superUser64.exe /ws`: it waits for the command and returns its exit code; it replaced PowerRun on 2026-12-18). The command gets the caller's environment, so the scripts set `NoDefaultCurrentDirectoryInExePath`; a user can set `windir` and `SystemRoot` in `HKCU\Environment` (an elevated process of that user gets them), so `startup.vbs` and KOS Toolbox take both from Windows before starting the scripts. A script run by hand from `Setup` still uses the user's values. The Visual C++ and DirectX runtimes, the browsers and the other tools are no longer in the image: the first-boot assistant, Install and Tools › Get tools download them from their vendors on request. Windows Notepad (classic) is the default for .txt and the other text types; VLC and Notepad++ are gone. Images are in `docs/assets/`.

The configuration menu installed in `ProgramData\TheKOS\Setup` has these steps:

1. Browser installation and configuration.
2. Driver installation and tweaks.
3. Support, fixes and Windows features.
4. Tweaks for apps, games, network and power.
5. System cleanup.
6. Miscellaneous resources.

## Post-install

The initial configuration is split into modules. `src/Windows/RunOnce.cmd` is a short orchestrator (log, security profile, the ACL of `TheKOS`, the list of modules, cleanup, restart); each part of the setup is a file in `src/ProgramData/TheKOS/bin/2/RunOnce/` (`10-identity`, `20-installers`, `42-services-disable`, `46-windows-update`, `58-scheduled-tasks`, ... `82-baseline`, `84-first-boot`), called in the order of the orchestrator's `call` lines, in the same process, so they share every variable. A module writes its log lines through the orchestrator (`call "%KOS_LIB%" --lib :KOSLog ...`) and logs `module START` first; a module that is missing or ends with an error is a `FAIL` (code 601) and the run goes on. `bin\2`, modules included, is removed at the end. Among other actions, the modules install dependencies, apply registry settings, change services, configure the BCD, adjust devices and remove temporary files. `Generate-KosExpected.ps1` follows the module calls, so `kos-expected.json` is built from them as before (only the `source` of each entry names the module and line).

Before testing a change:

- Read the corresponding module in `bin/2/RunOnce/` (and the call order in `RunOnce.cmd`).
- Check that the tweak is compatible with your hardware.
- Keep only one logical change per commit.
- Test the clean installation and also a later restart.
- Record the result and any regression found.

The boot order is as follows. On the 1st logon, `boot.bat` (all users' Startup folder) imports `TheKOS_reg.reg`, schedules `RunOnce.cmd` and restarts. On the 2nd logon, `RunOnce.cmd` runs and ends with another restart. Both run as administrator without a prompt because the NTLite preset leaves UAC off in the image, and both security profiles keep it off. The image also carries the KOS apps (KOS Toolbox with the equalizer, Governor, Engine, Firewall and Builder, in `Program Files\KOS\<app>` as KOS Setup installs them; the build copies each app's published folder and stops when one isn't published). The last module, `84-first-boot`, turns on KOS Engine's sign-in task, downloads Microsoft's .NET 8 Desktop Runtime, which the other apps need and whose license keeps it out of the image (`bin\3\dotnet-runtime.ps1`: pinned link, size, SHA-256 and signer checked before it runs, the runtime read back after), and registers the **first-boot assistant**: a `Run` entry of the user who installed starts `bin\3\first-boot.ps1` at each sign-in, which does nothing in RunOnce's own session and, on the 3rd boot, opens KOS Toolbox's assistant (not elevated when UAC is on; with UAC off, as both profiles leave it, it runs with the account's full rights) and removes the entry. If the runtime couldn't be downloaded (no network during RunOnce), it asks first whether to install it now (one administrator prompt when UAC is on) and asks again at the next sign-in until it is there. The assistant opens by itself only once and can be opened again from KOS Toolbox › Settings. From then on, on every logon, the scheduled task `\TheKOS\Startup` (Users group, highest privileges) runs `bin\3\startup.vbs` as administrator, which the `Run` key cannot do with UAC on.

## Downloads and integrity

The legacy updater (`TheKOS Updater.cmd`, which ran a script fetched from a mutable branch) and the old NVIDIA tool (`nvidia_tool.cmd`, which downloaded an executable without a hash) were removed from the image in Phase 2 (the build step `12-legacy-files` also deletes them, and the other files listed in `image/tests/legacy-files.txt`, from a base that an older build had already filled): updates will come from the Toolbox (signed manifest, opt-in, nothing installed without a click). What is left in the image that downloads is the Firefox installer (`Setup\1-Install-Browser\Firefox Installer.ps1`): it checks the SHA-512 that Mozilla publishes before it runs the setup. PCs installed from an older image keep both files until the Toolbox's update (Phase 2, item 3) deletes them. A test (`DownloadTripwireTests`) fails when any other image script starts downloading, and keeps a list of the Toolbox's known downloads from mutable branches and moving releases that the manifest work (Phase 2, item 2) has to remove; it is a tripwire, not a proof (a URL built from pieces at runtime, or on another host, is not seen). Before distributing a release, the project must:

- Pin each download to an immutable version.
- Publish and validate SHA-256 hashes.
- Verify Authenticode signatures when available.
- Abort the installation when a download or validation fails.
- Avoid running content fetched directly from a mutable branch.

Until these validations are implemented, manually review the origin and integrity of each file.

## Recommended testing

Every release must be validated first in a virtual machine, covering at least the following. Most of the system state is checked by `tests/verify-iso.ps1` (read-only; `[OK]`/`[FAIL]` per item, exit code = number of failures; `test-artifacts.ps1` must be next to it). It fails on the test VMs' agent, automatic sign-in and test accounts unless run with `-TestVm`; `tests/check-release-iso.ps1 -Iso <file>` (administrator) checks a built ISO for the same things offline, read-only, before it is released; it also fails when what the build put in the image names an account of the build PC as owner or in its permissions, or as the group of a KOS folder (`tests/image-owners.ps1`, which must be next to it and says where it looks; [building.md](building.md)).

- Clean installation and first boot, in both security profiles.
- Restart and shutdown.
- Ethernet and Wi-Fi networking.
- Audio, GPU and USB devices.
- Windows Update.
- AMD, Intel and NVIDIA driver installation.
- Relevant games and anticheats.
- Sleep, hibernation and power plans.
- `sfc /scannow` and `DISM /Online /Cleanup-Image /ScanHealth`.
- Update from the previous version.
- Backup and restore procedure.

Benchmarks must report hardware, Windows version, drivers, methodology and multiple runs. Average FPS alone is not sufficient evidence; include 1% low, frametime, memory usage, DPC latency and possible regressions.

## License and credits

The original work is MIT-licensed ([LICENSE](../LICENSE)); third-party software keeps its own terms ([THIRD-PARTY.md](../THIRD-PARTY.md)). Project created and maintained by [vzsxytsxs](https://github.com/vzsxytsxs), with tools and components belonging to their respective authors.
