# Third-party software

KOS uses programs, drivers and data made by other people. Each one stays under its author's license and terms; the MIT license of this repository does not cover them.

Rule (Phase 9, 2026-12-04): a third-party file goes into the KOS image only when its license text explicitly allows redistribution. Where the license is uncertain, the file stays out and the user gets it from the vendor (the first-boot assistant, the Install page or Tools › Get tools download the pinned official file, or open the official page). GPL code is never copied into KOS; GPL programs are shipped unmodified, with the license text and a link to their source.

## In the image (not in Git)

None of these files is in Git. [`manifests/dependencies.json`](manifests/dependencies.json) lists each file with its size and SHA-256 and the official download it comes from; `scripts\restore-dependencies.ps1 -Download` fetches them from the vendor and checks every hash (or `-Source <folder>` from a copy). The license texts the licenses ask for ship in `ProgramData\TheKOS\licenses` (and `tools\LICENSES` for the tools folder), tracked in Git.

| Id | Name | Version | License | Official page / license | Clause that allows shipping it | Checked |
|---|---|---|---|---|---|---|
| `7zip` | 7-Zip (x64 MSI) | 26.06 | GNU LGPL 2.1 or later, with the unRAR restriction and BSD parts | https://www.7-zip.org/download.html · [license](https://www.7-zip.org/license.txt) | "This library is free software; you can redistribute it and/or modify it under the terms of the GNU Lesser General Public License" and "Redistributions in binary form must reproduce related license information from this file." (license text shipped in ProgramData\TheKOS\licenses) | 2026-12-04 |
| `vivetool` | ViVeTool (with Albacore.ViVe, FeatureDictionary.pfs and Newtonsoft.Json) | 0.3.4 | GPL-3.0 (Newtonsoft.Json: MIT) | https://github.com/thebookisclosed/ViVe/releases · [license](https://github.com/thebookisclosed/ViVe/blob/master/LICENSE) | GPL-3.0: "You may convey verbatim copies of the Program's source code ... " and section 6 lets object code be conveyed with directions to the Corresponding Source; shipped unmodified with the GPL-3.0 text and the source link. Newtonsoft.Json MIT: "to use, copy, modify, merge, publish, distribute ... subject to the following conditions: The above copyright notice and this permission notice shall be included". | 2026-12-04 |
| `superuser` | superUser (`superUser64.exe`, 64-bit console build; runs commands as TrustedInstaller) | 6.2 | Apache-2.0 | https://github.com/mspaintmsi/superUser/releases · [license](https://github.com/mspaintmsi/superUser/blob/v6.2/LICENSE) | Apache-2.0 section 4: "You may reproduce and distribute copies of the Work ... in Source or Object form, provided that You meet the following conditions: (a) You must give any other recipients of the Work or Derivative Works a copy of this License" (license text shipped in ProgramData\TheKOS\licenses) | 2026-12-18 |
| `devmanview` | DevManView (x64) | 1.81 | NirSoft freeware license | https://www.nirsoft.net/utils/device_manager_view.html · [license](https://www.nirsoft.net/utils/device_manager_view.html) | "You are allowed to freely distribute this utility via floppy disk, CD-ROM, Internet, or in any other way, as long as you don't charge anything for this. If you distribute this utility, you must include all files in the distribution package, without any modification !" (the .chm and readme.txt ship in bin\3\DevManView) | 2026-12-04 |
| `devicecleanupcmd` | DeviceCleanupCmd (optional: placed by hand, its author forbids download tools) | 1.5.1 | Uwe Sieber freeware terms | https://www.uwe-sieber.de/misc_tools_e.html · [license](https://www.uwe-sieber.de/misc_tools_e.html) | "Allowed: - usage in any environment, including commercial - include in software products, including commercial ... Not allowed: - modify any of the files - offer for download by means of a \"downloader\" software" | 2026-12-04 |
| `edit` | Microsoft Edit | 2.0.0 | MIT | https://github.com/microsoft/edit/releases · [license](https://github.com/microsoft/edit/blob/main/LICENSE) | MIT: "to use, copy, modify, merge, publish, distribute ... subject to the following conditions: The above copyright notice and this permission notice shall be included" | 2026-12-04 |
| `presentmon` | PresentMon (console, x64) | 2.6.1 | MIT | https://github.com/GameTechDev/PresentMon/releases · [license](https://github.com/GameTechDev/PresentMon/blob/main/LICENSE.txt) | MIT: "to use, copy, modify, merge, publish, distribute ... subject to the following conditions: The above copyright notice and this permission notice shall be included" | 2026-12-04 |
| `hosts-lists` | hosts lists (`hosts`, `hosts_gdid`: Dan Pollock's list with its header, then a block of KOS's own lines; out of Git by owner decision, placed with -Source) | KOS copy | Dan Pollock's hosts file terms | https://someonewhocares.org/hosts/ · [license](https://someonewhocares.org/hosts/) | "You are free to copy and distribute this file for non-commercial uses, as long the original URL and attribution is included." | 2026-12-04 |
| `nvidia-profile-inspector` | NVIDIA Profile Inspector | 3.0.2.1 | MIT | https://github.com/Orbmu2k/nvidiaProfileInspector/releases · [license](https://github.com/Orbmu2k/nvidiaProfileInspector/blob/master/LICENSE) | MIT: "to use, copy, modify, merge, publish, distribute ... subject to the following conditions: The above copyright notice and this permission notice shall be included" | 2026-12-04 |
| `radeon-software-slimmer` | Radeon Software Slimmer (.NET Framework 4.8 build) | 1.13.0 | GPL-3.0 (bundles 7-Zip: GNU LGPL) | https://github.com/GSDragoon/RadeonSoftwareSlimmer/releases · [license](https://github.com/GSDragoon/RadeonSoftwareSlimmer/blob/main/LICENSE) | GPL-3.0 section 6: object code may be conveyed with directions to the Corresponding Source; shipped unmodified with the GPL-3.0 text and the source link. | 2026-12-04 |

## Not in the image, fetched on demand

- `rw-everything` (RW-Everything 1.7.0.0, `Rw.exe`): not shipped. The KOS Toolbox option *USB interrupt moderation off* installs it only after the user asks, and only when the file matches the SHA-256 pinned in `RwPackage` and in the `onDemand` section of `manifests/dependencies.json`. The download URL is empty until it is verified against the vendor page; until then the file is placed by hand. Its driver (RwDrv.sys) is on Microsoft's vulnerable driver blocklist, so the option checks the blocklist, Smart App Control, VBS and memory integrity first.
- `openshell` (Open-Shell 4.4.198, `OpenShellSetup_4_4_198.exe`, MIT, https://github.com/Open-Shell/Open-Shell-Menu): not shipped since Phase 10 (KOS Start is the KOS Start menu). The KOS Toolbox *Start menu* option *Open-Shell* downloads the setup from the pinned GitHub release link only when Open-Shell isn't installed, and runs it only when its size and SHA-256 match the manifest (the setup isn't Authenticode-signed upstream).
- `memtest-vulkan` (memtest_vulkan 0.5.0, `memtest_vulkan-v0.5.0.exe`, zlib license, https://github.com/GpuZelenograd/memtest_vulkan): not shipped. The KOS Toolbox VRAM test (GPU › Overclock) downloads the exe from the pinned GitHub release link on the first test, into an administrators-only folder, and runs it only when its size and SHA-256 match the manifest (checked again before every run; the exe isn't Authenticode-signed upstream). The zlib license allows redistribution; KOS still doesn't redistribute it.

- AutoEq's results (https://github.com/jaakkopasanen/AutoEq, its code under the MIT license; the measurement data has no licence, its owner calls this use a grey area he cannot formally permit: decision 0057, accepted by the owner of KOS): not shipped and not a program. Audio › Equalizer › *Find my headphones* downloads, only on the user's clicks, the list of models and the chosen model's `ParametricEQ.txt` text from raw.githubusercontent.com (docs/network.md) and saves it as an equalizer profile; nothing is kept besides that profile. Credited in the Toolbox's Settings › About, and each profile's notice names the source that measured it.
- SteamDB's file detection rules (https://github.com/SteamDatabase/FileDetectionRuleSets, MIT): not shipped and not downloaded. KOS Engine's list of the file names anti-cheats use (`GameAntiCheats.cs`) was written from its `[AntiCheat]` section; credited there and in docs/anticheat.md.

## Downloaded from the vendor by the Toolbox (not shipped by KOS)

Listed in [`manifests/downloads.json`](manifests/downloads.json) with a versioned link, SHA-256 and the publisher that must have signed what runs (see [docs/network.md](docs/network.md)). KOS does not redistribute them: the user's PC downloads Microsoft's or the vendor's own file when the user asks.

| Id | Name | Version | Publisher | Used by |
|---|---|---|---|---|
| `firefox` | Mozilla Firefox installer | 161.0.1 | Mozilla Corporation | Install page and first-boot assistant |
| `brave` | Brave installer (standalone, silent) | 1.100.62 | Brave Software, Inc. | Install page and first-boot assistant |
| `librewolf` | LibreWolf installer | 161.0.1-1 | OSSign (Scheibling Consulting AB) | Install page and first-boot assistant |
| `notepadplusplus` | Notepad++ installer (x64, GPL-3.0-or-later) | 8.9.9.1 | NOTEPAD++ | Install page (optional, on a click) |
| `vc2005-x64` | Visual C++ 2005 SP1 runtime (x64) installer | 8.0.61000 | Microsoft Corporation | Install page and first-boot assistant |
| `vc2005-x86` | Visual C++ 2005 SP1 runtime (x86) installer | 8.0.61001 | Microsoft Corporation | Install page and first-boot assistant |
| `vc2008-x64` | Visual C++ 2008 SP1 runtime (x64) installer | 9.0.30729.6161 | Microsoft Corporation | Install page and first-boot assistant |
| `vc2008-x86` | Visual C++ 2008 SP1 runtime (x86) installer | 9.0.30729.6161 | Microsoft Corporation | Install page and first-boot assistant |
| `vc2010-x64` | Visual C++ 2010 SP1 runtime (x64) installer | 10.0.40219 | Microsoft Corporation | Install page and first-boot assistant |
| `vc2010-x86` | Visual C++ 2010 SP1 runtime (x86) installer | 10.0.40219 | Microsoft Corporation | Install page and first-boot assistant |
| `vc2012-x64` | Visual C++ 2012 Update 4 runtime (x64) installer | 11.0.61030 | Microsoft Corporation | Install page and first-boot assistant |
| `vc2012-x86` | Visual C++ 2012 Update 4 runtime (x86) installer | 11.0.61030 | Microsoft Corporation | Install page and first-boot assistant |
| `vc2013-x64` | Visual C++ 2013 runtime (x64) installer | 12.0.40664 | Microsoft Corporation | Install page and first-boot assistant |
| `vc2013-x86` | Visual C++ 2013 runtime (x86) installer | 12.0.40664 | Microsoft Corporation | Install page and first-boot assistant |
| `vc14-x64` | Visual C++ 2015-2022 runtime (x64) installer | 14 (resolved from aka.ms/vs/17/release on 2026-12-04) | Microsoft Corporation | Install page and first-boot assistant |
| `vc14-x86` | Visual C++ 2015-2022 runtime (x86) installer | 14 (resolved from aka.ms/vs/17/release on 2026-12-04) | Microsoft Corporation | Install page and first-boot assistant |
| `directx-jun2010` | DirectX End-User Runtime (June 2010) | 9.29.1974 | Microsoft Corporation | Install page and first-boot assistant |
| `dotnet-8` | .NET 8 Desktop Runtime installer (x64) | 8.0.34 | .NET (Microsoft Corporation) | Install page, and the image's first boot (`bin\3\dotnet-runtime.ps1`) |
| `tool-everything` | Everything (portable, x64) | 1.4.1.1032 | voidtools PTY LTD | Tools › Get tools (into the tools folder) |
| `tool-systeminformer` | System Informer (portable) | 4.0.26241.138 | Winsider Seminars & Solutions Inc. | Tools › Get tools (into the tools folder) |
| `tool-cpuz` | CPU-Z | 3.02.1 | CPUID | Tools › Get tools (into the tools folder) |
| `tool-wiztree` | WizTree | 4.35 | Antibody Software Limited | Tools › Get tools (into the tools folder) |
| `tool-ycruncher` | y-cruncher | 0.8.7.9547b | not signed by its developer | Tools › Get tools (into the tools folder) |
| `tool-cru` | Custom Resolution Utility | 1.5.3 | not signed by its developer | Tools › Get tools (into the tools folder) |
| `tool-gointerruptpolicy` | GoInterruptPolicy | 1.9.0 | not signed by its developer | Tools › Get tools (into the tools folder) |
| `tool-explorerpp` | Explorer++ | 1.4.0 | not signed by its developer | Tools › Get tools (into the tools folder) |
| `tool-memreduct` | Mem Reduct | 3.5.2 | not signed by its developer | Tools › Get tools (into the tools folder) |
| `tool-simplewall` | simplewall | 3.8.7 | not signed by its developer | Tools › Get tools (into the tools folder) |
| `tool-hibit` | HiBit Uninstaller | 4.0.10 | not signed by its developer | Tools › Get tools (into the tools folder) |
| `tool-dismpp` | Dism++ | 10.1.1002.1B | not signed by its developer | Tools › Get tools (into the tools folder) |
| `tool-mvolt` | mVolt+ | 0.51.1 | not signed by its developer | Tools › Get tools (into the tools folder) |
| `vlc` | VLC media player installer | 3.0.24 | VideoLAN | Install page (optional) |

Link only (Tools › Get tools opens the official page; the Toolbox downloads nothing): Display Driver Uninstaller (https://www.wagnardsoft.com/), LatencyMon (https://www.resplendence.com/latencymon), HWiNFO (https://www.hwinfo.com/download/), GPU-Z (https://www.techpowerup.com/gpuz/), NVCleanstall (https://www.techpowerup.com/nvcleanstall/), Sysinternals (Process Explorer, Autoruns, Process Monitor, TCPView) (https://learn.microsoft.com/sysinternals/), TestMem5 (https://testmem.tz.ru/), DeviceCleanup and UsbTreeView (https://www.uwe-sieber.de/misc_tools_e.html), NirSoft NetworkLatencyView and ServiWin (https://www.nirsoft.net/), Geek Uninstaller (https://geekuninstaller.com/), Snappy Driver Installer Origin (https://www.glenn.delahoy.com/snappy-driver-installer-origin/), WinNTSetup (https://msfn.org/board/topic/149612-winntsetup/), TCP Optimizer (https://www.speedguide.net/downloads.php), Process Lasso (https://bitsum.com/), MSI_util v3 (https://forums.guru3d.com/threads/windows-line-based-vs-message-signaled-based-interrupts-msi-tool.378044/), Affinity Checker (Interrupt Affinity Checker) (https://github.com/SheMelody/interrupt-checker/releases), Process Affinity Changer (https://github.com/SheMelody/process-affinity-changer/releases).

## Shipped with KOS Engine (not in Git)

The text reader's library and models, in `KOS\engine\ocr` beside `KosOcr.exe`. Listed in `manifests/dependencies.json` under `engineOcr`; `shell\build.cmd` fetches them and checks their size and SHA-256 on every build.

| Id | Name | Version | License | Source | Where it goes | Checked |
|---|---|---|---|---|---|---|
| `onnxruntime` | ONNX Runtime (Microsoft), Windows x64, CPU | 1.32.0 | MIT | https://github.com/microsoft/onnxruntime/releases/tag/v1.32.0 | `onnxruntime.dll`, unmodified, with its `LICENSE` and `ThirdPartyNotices.txt` beside it. Its headers are only used to build. | 2026-12-30 |
| `ppocrv5-mobile-det` | PP-OCRv5 mobile text detection (PaddlePaddle), ONNX | revision e6f4fa85 | Apache-2.0 | https://huggingface.co/PaddlePaddle/PP-OCRv5_mobile_det_onnx | `det.onnx`, unmodified, with the license beside it (`PaddleOCR-LICENSE.txt`) | 2026-12-30 |
| `ppocrv5-latin-mobile-rec` | PP-OCRv5 mobile Latin text recognition (PaddlePaddle), ONNX | revision 89d3a50e | Apache-2.0 | https://huggingface.co/PaddlePaddle/latin_PP-OCRv5_mobile_rec_onnx | `rec.onnx`, unmodified, same license file | 2026-12-30 |
| `ppocrv5-latin-mobile-rec-letters` | The recognition model's settings, with its list of letters | revision 89d3a50e | Apache-2.0 | same page | `rec.yml`, unmodified, same license file | 2026-12-30 |

The Visual C++ runtime ONNX Runtime needs (`msvcp140.dll`, `msvcp140_1.dll`, `vcruntime140.dll`, `vcruntime140_1.dll`) goes beside it too: Microsoft's redistributable files, copied from the Visual Studio Build Tools that compile KOS (`VC\Redist`, the folder its license terms allow to be shipped with a program). They follow the version of those Build Tools, so they have no pinned hash: `shell\ocr\check-runtime.ps1` stops the build unless each one has a valid Microsoft signature.

## Compiled into KOS from a pinned source release (not in Git)

| Name | Version | License | Source | Where it goes | Checked |
|---|---|---|---|---|---|
| RNNoise (noise suppression, with its trained model) | 0.2 (tag `v0.2`, commit 904a876dce1f9ab8860c0a5000ed151f9f6eef58) | BSD-3-Clause | https://github.com/xiph/rnnoise/releases/download/v0.2/rnnoise-0.2.tar.gz, SHA-256 `90fce4b00b9ff24c08dbfe31b82ffd43bae383d85c5535676d28b0a2b11c0d37`, pinned in `toolbox/apo/build.cmd` · [license](https://github.com/xiph/rnnoise/blob/v0.2/COPYING) | Compiled unmodified into `KosEqApo.dll` (KOS Mic's noise suppression). The license asks: "Redistributions in binary form must reproduce the above copyright notice, this list of conditions and the following disclaimer in the documentation and/or other materials provided with the distribution." Its `COPYING` ships beside the DLL as `KosEqApo-RNNoise-COPYING.txt`. | 2026-12-16 |

## In Git, with their license

| Path | What | License |
|---|---|---|
| `toolbox/src/KosToolbox.Core/SystemInfo/PawnIO/` (`IntelMSR.bin`, `AMDFamily17.bin`) | PawnIO.Modules 0.2.11, signed modules embedded in the toolbox as PawnIO's documentation asks; source at github.com/namazso/PawnIO.Modules | LGPL-2.1 (`COPYING` in the same folder) |
| `image/src/ProgramData/TheKOS/bin/2/PhotoViewer-FTA.ps1` | File type association helper derived from Danysys's work | MIT (`PhotoViewer-FTA-LICENSE.txt` beside it) |
| `image/src/ProgramData/TheKOS/licenses/`, `image/src/ProgramData/TheKOS/tools/LICENSES/` | The license texts of the programs above | Each under its own terms |
| `image/src/Windows/co.pow` | KOS's own desktop power plan (a binary `powercfg` export). First-party work, listed in `manifests/dependencies.json` under `firstParty`, not under `dependencies` | MIT (this repository) |
| `image/src/ProgramData/TheKOS/Setup/**/credits to ...` | Empty marker files that credit the people whose tweaks inspired some scripts | - |

## Images in the KOS Toolbox

| Path | What | Source and terms |
|---|---|---|
| `toolbox/src/KosToolbox/Assets/WhatsNew/*.png`, `toolbox/src/KosToolbox/Assets/FirstBoot/*.png` | Screenshots of KOS's own apps for *What's new* and the first-boot assistant | First-party (MIT, this repository). Taken from the real windows: KOS Toolbox and KOS Governor pages with sample data (the `/ui-shot` probes: made-up devices, games, captures and log rows; the game covers are abstract pictures drawn for it, no real game's art), KOS Start (`KosStart.exe`) and KOS Bar in a clean test VM over VNC, with its test account and a made-up player title. Some show third-party program icons as Windows or KOS Start draws them (File Explorer, Settings, Task Manager). |
| `toolbox/src/KosToolbox/Assets/Setup/firefox.png` | Mozilla Firefox logo, unmodified, resized; shown next to its name where the user chooses to install it (Install page, first-boot assistant) | Mozilla's trademark policy allows its logos to truthfully refer to Firefox, unmodified and without implying endorsement (https://www.mozilla.org/en-US/foundation/trademarks/policy/; logos at https://brand.mozilla.com). Firefox and the Firefox logo are trademarks of the Mozilla Foundation in the U.S. and other countries; KOS is not affiliated with or endorsed by Mozilla. |
| `toolbox/src/KosToolbox/Assets/Setup/brave.png` | Brave logo, unmodified, resized; same use | Brave publishes its logos for download (https://brave.com/brave-branding-assets/) and states no rules for this use; shown only to name the browser being installed. Brave is a trademark of Brave Software, Inc.; KOS is not affiliated with it. |
| `toolbox/src/KosToolbox/Assets/Setup/librewolf.png` | LibreWolf logo, unmodified, resized; same use | LibreWolf's site (https://librewolf.net, its content under the AGPL-3.0 per https://librewolf.net/license-disclaimers/) carries the icon (https://librewolf.net/icon.svg); shown only to name the browser being installed. KOS is not affiliated with LibreWolf. |
| `toolbox/src/KosToolbox/Assets/Setup/notepadplusplus.png` | Notepad++'s chameleon, resized to 128 px; same use | From the Notepad++ repository at v8.9.9.1 (`PowerEditor/misc/chameleon/chameleon-pencil-200.png`, GPL-3.0); shown only to name the editor being installed. KOS is not affiliated with Notepad++. |

The other icons in `Assets/Setup` name the program next to them on the Install, Debloat and Tools pages in the same way.

## What changed in Phase 9: stays, becomes a download, leaves

| Before (in the image) | Now | Why |
|---|---|---|
| 7-Zip 26.02 | Stays (26.06) | Maintainer decision; LGPL, license text shipped. |
| ViVeTool, Albacore.ViVe, FeatureDictionary, Newtonsoft.Json | Stays | RunOnce uses it; GPL-3.0 / MIT, shipped unmodified with the license and the source link. |
| PowerRun 1.6 | Left on 2026-12-18; superUser 6.2 replaces it | Since 1.7 PowerRun refuses command lines and Sordum offers only its newest release, so it could no longer be downloaded in a form the KOS scripts can use (ISO 20261212 shipped 1.9 and every TrustedInstaller step did nothing). superUser is Apache-2.0, has versioned GitHub releases (pinned URL and SHA-256), and with `/ws` waits for the command and returns its exit code. KOS Setup deletes an old install's `PowerRun.exe` only when it is exactly the 1.6.0.0 file KOS shipped. |
| DevManView 1.81 (it was the 32-bit build) | Stays (x64 build) | KOS scripts use it; NirSoft allows free distribution with all its files. |
| DeviceCleanupCmd | Stays, optional, placed by hand | Its author allows including it but forbids downloaders, so the build doesn't fetch it; without it the cleanup skips that step. |
| Microsoft Edit 1.2.1 | Stays (2.0.0) | MIT. |
| PresentMon | Stays (2.6.1) | The Toolbox and KOS Governor use it; MIT. |
| Open-Shell 4.4.198 | Leaves the image (Phase 10); downloaded on demand | MIT; KOS Start is the Start menu. The Toolbox installs Open-Shell from its pinned release when the user chooses it. |
| NVIDIA Profile Inspector 3.0.2.1 | Stays (tools folder) | The Toolbox GPU page uses it; MIT. |
| Radeon Software Slimmer | Stays (1.13.0, tools folder) | The Toolbox AMD action opens it; GPL-3.0, unmodified, with the license and the source link. |
| hosts lists | Stays in the image, out of Git | The list's header allows non-commercial copies with attribution (the header the old copy had lost is back). A public MIT repository can't promise non-commercial use, so by owner decision the files stay out of Git: the builder places them with -Source. |
| Visual C++ runtimes (all-in-one repack) | Becomes a download | Microsoft limits redistribution of the runtime package to licensed Visual Studio users: uncertain for an image. The first-boot assistant and Install › Game runtimes run Microsoft's own installers. |
| DirectX June 2010 runtime | Becomes a download | Its terms allow it only together with "your application": uncertain. Same path as the runtimes. |
| Brave and Chrome installers | Leave; browsers become a download | Browsers are chosen in the first-boot assistant and on the Install page: Firefox, Brave and LibreWolf are pinned. Chrome is not pinned: it installs from the winget repository (Microsoft), only on a click. |
| Tools folder (CPU-Z, DDU, HWiNFO, GPU-Z, LatencyMon, Sysinternals, Everything, System Informer, WizTree, TestMem5, y-cruncher, CRU, Explorer++, NirSoft tools, Mem Reduct, simplewall, HiBit, Geek, Dism++, SDIO, WinNTSetup, TCP Optimizer, Process Lasso, Cleanmgr+, Special K and others) and their Start menu shortcuts | Becomes a download or a link | No license text found for them allows shipping them in an image, or (DDU) the license would but the official download can't be fetched and checked automatically; the table below lists the ones the Toolbox calls. Tools › Get tools downloads the pinned ones (the `tool-*` rows above) and opens the official page of the others. |
| NVCleanstall, Snappy Driver Installer Origin, Dism++, Cleanmgr+ shortcuts in Setup | Leaves | Their programs left the image; the Tools page links them. |
| ExplorerPatcher setup | Leaves | GPL-2.0 binary; the optional Setup script opens its official releases page when it isn't installed. |
| VLC | Leaves the image; optional on the Install page | Maintainer decision; KOS Video opens video. A pinned VideoLAN download (GPL-2.0-or-later), installed only on a click. |
| Notepad++ (installer, Default profile config, associations) | Leaves the image; optional on the Install page | Maintainer decision; Windows Notepad (classic) is the default for .txt and the other text types. The Install page offers it as a pinned download (official GitHub release v8.9.9.1, SHA-256 and the signer NOTEPAD++ checked, GPL-3.0-or-later), installed only on a click and never made the default editor. |
| Community power plans | Leaves | No author or license. |
| Open-Shell skin Fluent-Metro | Leaves | Its repository has no license; Open-Shell's own Metro skin is used. |
| hidusbf | Leaves | Its repository has no license. |
| nvidiaProfileInspector_UNLOCKED, Affinity_Checker, ProcessAffinityChanger, MSI_util_v3, PCIutil, qres, NVPMManager, PowerSettingsExplorer, NVCP | Leaves | Unknown author, no official page or no license; KOS doesn't need them. mVolt+ left too and came back as a Tools page download (`tool-mvolt`, from its author's GitHub releases; unsigned, no license found) by the maintainer's decision: KOS doesn't ship it. |
| SCEWIN | Leaves | No public official download; the BIOS page copies the one the user chooses (AMI-signed) into the tools folder. |

superUser's executables are not Authenticode-signed upstream: the pin is the release zip's size and SHA-256 (the same value as the release's own `SHA256SUMS` and GitHub's asset digest) and the SHA-256 of `superUser64.exe` inside it.

Unversioned vendor links: DevManView and DeviceCleanupCmd are published only under a fixed name that the vendor replaces with each release. The SHA-256 pin keeps the restore fail-closed: after a new release the download stops matching and `restore-dependencies.ps1` places nothing until the manifest is updated (check the new file and its license, then pin it).

## Toolbox features that used a program from the tools folder

| Program | Toolbox feature | Why it left the image | Now |
|---|---|---|---|
| CPU-Z (CPUID) | Home › Memory: SPD and timings read in CPU-Z's report mode | CPUID publishes it as freeware; no text on its pages allows redistribution | Tools › Get tools opens cpuid.com; once CPU-Z is in the tools folder the feature works as before |
| Display Driver Uninstaller (Wagnardsoft) | GPU › Driver: DDU | MIT (its License.txt), so shipping it would be allowed, but its official download sits behind an anti-bot check that neither the build nor the Toolbox may get around, so KOS can't fetch and check it | Tools › Get tools opens wagnardsoft.com; the DDU button says it is missing until DDU is in the tools folder |
| nvidiaProfileInspector_UNLOCKED | GPU: *hidden settings* button | Unknown author, no official page or license | Gone; the button stays disabled (NVIDIA Profile Inspector itself stays in the image) |
| aria2c, headsetcontrol | Install page downloads; headset battery | They were never in the image: the Toolbox uses them only when the user puts them in the tools folder | Unchanged |

## In the KOS phone app (APK)

The Android app in `phone/` is built by Gradle (CI, or `docs/phone-app.md`), which fetches these libraries from Google's Maven repository and Maven Central at the versions pinned in `phone/app/build.gradle.kts` and `phone/build.gradle.kts`; none is in Git. The APK carries them; it holds the list and the Apache License 2.0 text in `assets/third-party.txt`, shown under *Licences* in the app (`LicencesTest` checks that every shipped library's version is listed). None of them has a NOTICE file.

| Library | Version | License | Official page | Clause that allows shipping it | Checked |
|---|---|---|---|---|---|
| AndroidX Activity Compose | 1.9.3 | Apache-2.0 | https://developer.android.com/jetpack/androidx/releases/activity | Apache-2.0 section 4: "You may reproduce and distribute copies of the Work or Derivative Works thereof in any medium ... provided that You meet the following conditions: (a) You must give any other recipients of the Work or Derivative Works a copy of this License" | 2026-12-06 |
| Jetpack Compose (UI, Foundation, Material 3) | BOM 2025.03.01 | Apache-2.0 | https://developer.android.com/jetpack/androidx/releases/compose | Same (Apache-2.0 section 4) | 2026-12-18 |
| CameraX (camera2, lifecycle, view) | 1.5.3 | Apache-2.0 | https://developer.android.com/jetpack/androidx/releases/camera | Same (Apache-2.0 section 4) | 2026-12-18 |
| ZXing core | 3.5.4 | Apache-2.0 | https://github.com/zxing/zxing | Same (Apache-2.0 section 4) | 2026-12-15 |
| Kotlin standard library | 2.2.21 | Apache-2.0 | https://kotlinlang.org | Same (Apache-2.0 section 4) | 2026-12-18 |
| Brought along by those (Gradle's `releaseRuntimeClasspath`): the other AndroidX libraries they use, kotlinx.coroutines 1.8.1, JetBrains annotations 23.0.0, JSpecify annotations 1.0.0, Guava ListenableFuture 1.0, AutoValue annotations 1.6.3 | as listed | Apache-2.0 | https://developer.android.com/jetpack/androidx · https://github.com/Kotlin/kotlinx.coroutines · https://github.com/JetBrains/java-annotations · https://jspecify.dev · https://github.com/google/guava · https://github.com/google/auto | Same (Apache-2.0 section 4) | 2026-12-18 |

Only used to build or test, not in the APK: the Android Gradle plugin 8.13.0, the Kotlin compiler 2.2.21, Gradle 8.14.3 (Apache-2.0), JUnit 4.13.2 (EPL-1.0) and org.json 20260814 (public domain) for the JVM tests.

## Windows itself

KOS is a set of scripts and apps that change a Windows image the user downloads from Microsoft. The Windows 11 license terms (the copy Windows ships, `C:\Windows\System32\en-US\Licenses\...\license.rtf`, section *Restrictions*; read 2026-12-05) say you may not "publish, copy (other than the permitted backup copy), rent, lease, or lend the software". So KOS does not publish a ready-made ISO, and never did: each user builds theirs from Microsoft's official media with KOS Builder or `image\building\build.cmd`, and activates Windows with their own license.
