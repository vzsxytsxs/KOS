# Building the image

Moved from the KOS-W11 README. Paths are relative to `image/`.

## Development requirements

- A computer or virtual machine running Windows.
- An original, legitimate Windows 11 ISO.
- An NTLite version compatible with the project's preset.
- Free space to extract, mount and rebuild the image.
- Administrator privileges.
- A VM with snapshots to validate the image before using it on real hardware.

## Building the image

> [!IMPORTANT]
> NTLite is still manual; from there on, `building/build.cmd` does the rest. Review each step before running it.

Current development flow:

1. Get an original Windows 11 26H2 ISO from an official channel and extract it to `C:\base`. Its `boot.wim` must carry the boot signed with the new Secure Boot certificate (`Windows\Boot\EFI_EX`, `FONTS_EX` and `DVD_EX`, present since the April 2024 updates); the official 26H2 ISO has it.
2. Create a test virtual machine and a clean snapshot.
3. Import `building/ntlite.xml` into NTLite, confirm that the image version matches the one the preset expects and review the components marked for removal.
4. Run `building/build.cmd` (asks for administrator). **T** (test) and **R** (release) do everything: they mount `install.wim`, run the steps in `building/steps/install` (copy `src/`, remove Recall, ResetBase, .NET 3.5 and removal of `sources\sxs`, `prepareiso.cmd`, catroot2, Chinese, Japanese and Korean fonts, modem, IrDA and smart card drivers, IME, F12 and the 32-bit voice from `SysWOW64`) and the chosen extras, trim `boot.wim` with `building/steps/boot`, unmount and create `C:\Final.iso`. Before starting, the build asks about the extras (default: none on T, ESD on R):
   - `edge-webview2`: removes Edge, Edge Update and WebView2; apps that use WebView2 (new Outlook, Teams) do not open until it is reinstalled.
   - `winre`: removes the recovery environment (605 MB).
   - `lockapp`: removes the lock screen; Windows goes straight to the password, also on Win+L (writes the `NoLockScreen` policy).
   - `winsxs`: removes WinSxS, which **turns off Windows servicing**: after installing there is no Windows Update, `sfc`, `DISM /RestoreHealth` or new optional feature, and .NET 3.5 is not enabled (enabled offline it stays pending until the first boot, which needs WinSxS). The step first removes the WMIC feature on demand offline (Setup would remove it before the first logon, and without WinSxS that removal never finishes and breaks every later DISM query), then refuses an image with pending operations (`WinSxS\pending.xml`).
   - `esd`: `install.esd` instead of `install.wim`, much smaller; takes about an hour.

   The extras used are recorded in `HKLM\SOFTWARE\TheKOS\BuildExtras`, which `tests/verify-iso.ps1` reads. Each step is a file (the extras live in `building/steps/extras`); to turn one off, change its extension to `.off`. ResetBase only runs if the image has no pending operations, and .NET 3.5 enabled offline stays pending until the first boot. That is why NetFX3 is not in the NTLite preset: the build enables it from `sources\sxs` after ResetBase, at the ISO's version (without the .NET cumulative update).
5. Validate the installation in a VM without important data. After the first boot, check networking, audio, video, updates, system integrity and the features you need for your use.

`prepareiso.cmd` permanently removes files from the mounted image.

**A base from a Windows ISO.** `building/prepare-base.ps1 -Iso <file.iso> -Destination <new folder> -ResultFile <json>` (KOS Builder's *Windows ISO* card) attaches the ISO read-only, copies it into a folder that must be new or empty (a base that builds changed is never overwritten), clears the read-only attribute and writes the ISO's SHA-256 to compare with the one the download page lists. A base made this way has not been through the image preset step above, so a build from it is not yet the same image as KOS's. KOS Builder also checks the image: Pro edition only, en-US or pt-BR, and a build in `data/validated-windows-builds.json`; any other build or language is built only after its build number is typed in the page.

**Stages and resume.** A T or R build runs as stages (`preflight`, `mount`, `install:<step>`, `extra:<step>`, `mark`, `unmount`, `boot`, `convert`, `iso`) and prints `##kos stage <id> start|done|skip|fail` around each; KOS Builder splits its log by them (`kos-build-logs\<date-time>` next to the ISO). Until the ISO is written the build keeps its state in `-StateFile` (default: the mount folder's path plus `.kos-build.json`): the stages done and a stamp of the DISM mount and of `install.wim`/`install.esd`, `boot.wim` and the ISO. `build.cmd -Run T -Resume` goes on from the stage that stopped (with the extras it had), remounting an image DISM marks as needing it after a restart; it refuses when the paths or kind differ, other extras are given, or the stamp changed (mounted again, a file changed). A failed install step is run again on top of what it already changed in the mounted image. Running a step by hand from the menu drops the state. DISM, `reg` and `oscdimg` run through `Invoke-Native` (`building/build-lib.ps1`): their stderr is plain text, so redirecting the whole build to a file (`*>`) no longer stops it at oscdimg's progress.

**Preflight.** Before a T or R build, `build.ps1` runs `building/preflight.ps1`, which only reads: administrator, `dism.exe`, `oscdimg` (Windows ADK), the base folder (`sources\install.wim`, `sources\boot.wim`, `boot\etfsboot.com`, `efi\microsoft\boot\efisys.bin`; a folder with only `install.esd`, or with both, fails, because the build mounts `install.wim`), no other image mounted where the build mounts (the same `install.wim` there is a build that stopped: a warning), free space per drive (about 25 GB where the mount goes, the base folder's size plus 1 GB where the ISO goes, one more `install.wim` next to the base folder while it is exported), the 2023 boot files in `boot.wim` (skipped when `40-boot-2023` is turned off) and the Windows build and edition of `install.wim`. A failed check stops the build before anything is mounted. **KOS Builder** (`builder/`) runs the same script and shows the list; it also compares the build with `data/validated-windows-builds.json` (the builds KOS was verified on, each with its evidence): any other build is built only after a typed confirmation.

**What a KOS install leaves on the system.** The first install step (`05-kos-expected.ps1`) regenerates `src/ProgramData/TheKOS/bin/2/kos-expected.json` with `building/Generate-KosExpected.ps1`: registry values, deleted keys, scheduled tasks, removed packages and NTLite components, optional features and deleted files, read from `ntlite.xml`, `boot.bat`, `RunOnce.cmd` (with `7zip-pexp.bat` and the `.reg` where they run), the startup scripts and `prepareiso.cmd`, in the order they run. Only what is the same on every PC goes in: lines under an `if`, behind a conditional `goto`, in `for /f` loops or with a run-time variable, and the hardware and security-profile scripts, are left out (`-ListSkipped` lists them); app preferences and values Windows changes by itself are excluded in the script. The KOS Toolbox embeds a copy (`toolbox/src/KosToolbox.Core/KosState/kos-expected.json`, its *KOS state* page) to find what Windows Update, `sfc` or `DISM` reverted: copy the file there when it changes (a toolbox test compares them). Its `snapshotKeys` list every key the KOS files write or delete, the left-out lines and the hardware and profile scripts included; at the end of `RunOnce.cmd`, before `bin\2` is deleted and the PC restarts, `bin\2\Capture-KosBaseline.ps1` saves what those keys hold on that PC (and the state of the KOS scheduled tasks) to `%ProgramData%\TheKOS\Baseline\kos-baseline.json`, in a folder only administrators can change (log code 304 when it fails, details in `kos-baseline.log`). `tests/check-kos-expected.ps1` checks that the file is up to date and spot-checks the order rules; `tests/check-kos-baseline.ps1` runs the capture against the current PC without writing anything.

**Secure Boot.** The official 26H2 ISO still boots through the old certificate (Microsoft Windows Production PCA 2011, which expires in October 2026 and is being revoked). The `building/steps/boot/40-boot-2023.ps1` step swaps the ISO's boot for the one signed with **Windows UEFI CA 2023**, using the files from `boot.wim` itself, as Microsoft's `Make2023BootableMedia.ps1` does (KB5053484), and `oscdimg` starts using `efisys_ex.bin`. The generated ISO only boots with Secure Boot on in PCs that already have the 2023 certificate in firmware (those updated since 2024 do). To generate an ISO with the old boot, change the step's extension to `.off`.
