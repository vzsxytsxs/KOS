# Third-party software

KOS uses programs, drivers and data made by other people. Each one stays under its author's license and terms; the MIT license of this repository does not cover them.

**None of the files in the first table is in Git.** `manifests/dependencies.json` lists them with path, size, SHA-256, version and Authenticode result read from the original files; `scripts/restore-dependencies.ps1` puts them back from a source folder and checks every hash. The official URL and the license of each one are **not verified yet** (marked `unverified`): they are filled in from the vendor's own page, never from memory, and a download is only accepted when its SHA-256 matches.

"Redistribution" says whether KOS may ship the file in a public image or release: `unverified` means nobody has checked the vendor's terms yet, `uncertain` means there is a concrete doubt (the maintainer decided to keep these out of Git until it is settled). Neither is a permission. Where there is doubt, the file is not included.

## Not in Git (listed in the dependency manifest)

| Id | Name | Version | Vendor / copyright (from the file) | License | Official URL | Redistribution |
|---|---|---|---|---|---|---|
| `bin/4-TCPOptimizer` | SG TCP Optimizer Application | 4.1.1.0 | Speed Guide Inc. | unverified | unverified | unverified |
| `bin/7z2602-x64` | 7z2602-x64 | - | - | unverified | unverified | unverified |
| `bin/Albacore.ViVe` | Albacore.ViVe | 2025.3.10.0 | Copyright © @thebookisclosed 2025 | unverified | unverified | unverified |
| `bin/BraveBrowserSetup` | BraveSoftware Update | 1.3.361.151 | BraveSoftware Inc. | unverified | unverified | unverified |
| `bin/ChromeSetup` | Google Installer | 136.0.7079.0 | Google LLC | unverified | unverified | unverified |
| `bin/DeviceCleanupCmd` | DeviceCleanupCmd | 1,5,1,0 | Uwe Sieber - www.uwe-sieber.de | unverified | unverified | unverified |
| `bin/devmanview` | DevManView | 1.81 | NirSoft | unverified | unverified | unverified |
| `bin/edit` | edit | 1.2.1 | © Microsoft Corporation. All rights reserved. | unverified | unverified | unverified |
| `bin/ep_setup` | ExplorerPatcher | 26100.8457.70.3 | ExplorerPatcher Developers | unverified | unverified | unverified |
| `bin/FeatureDictionary` | FeatureDictionary | - | - | unverified | unverified | unverified |
| `bin/lightshot` | lightshot | 5.5.0.7 | Skillbrains | unverified | unverified | unverified |
| `bin/Newtonsoft.Json` | Json.NET | 13.0.3.27908 | Newtonsoft | unverified | unverified | unverified |
| `bin/npp.8.9.8.1.Installer.x64` | Notepad++ | 8.9.8.1 | Don HO don.h@free.fr | unverified | unverified | unverified |
| `bin/NVCP` | NVIDIA Control Panel | 8.1.940.0 | NVIDIA Corporation | unverified | unverified | unverified |
| `bin/NVPMManager` | Nvidia PowerMizer Manager | 0.9.9.0 | somemorebytes | unverified | unverified | unverified |
| `bin/OpenShellSetup_4_4_198` | Open-Shell | 4.4.198 | Open-Shell | unverified | unverified | unverified |
| `bin/PCIutil by Bored` | PCIutil by Bored | - | - | unverified | unverified | unverified |
| `bin/PowerRun` | PowerRun | 1.6.0.0 | www.sordum.org | unverified | unverified | unverified |
| `bin/PowerSettingsExplorer` | PowerSettings | 1.0.0.0 | Copyright © 2017 | unverified | unverified | unverified |
| `bin/processlassosetup64` | Process Lasso | 18.3.0.34 | Bitsum LLC | unverified | unverified | unverified |
| `bin/qres` | qres | - | - | unverified | unverified | unverified |
| `bin/SpecialK` | Special K | 26.9.17 | The Special K Group | unverified | unverified | unverified |
| `bin/ViVeTool` | ViVeTool | 0.3.4.0 | Copyright © @thebookisclosed 2025 | unverified | unverified | unverified |
| `bin/vlc-3.0.23-win64` | vlc-3.0.23-win64 | - | - | unverified | unverified | unverified |
| `community-power-plans` | community-power-plans | - | - | unverified | unverified | uncertain |
| `directx-jun2010` | Microsoft® DirectX for Windows® | 4.9.0.0904 | Microsoft Corporation | unverified | unverified | unverified |
| `hidusbf` | USB Mouse Rate Adjuster | 1.3.0.0 | SweetLow | unverified | unverified | uncertain |
| `hosts-lists` | hosts-lists | - | - | unverified | unverified | uncertain |
| `open-shell-skin` | open-shell-skin | - | - | unverified | unverified | uncertain |
| `presentmon` | presentmon | - | - | unverified | unverified | unverified |
| `tools/Affinity_Checker` | Melody's Interrupts Assignment Checker | 1.0.0.0 | Melody | unverified | unverified | unverified |
| `tools/Autoruns` | Sysinternals autoruns | 14.3 | Sysinternals - www.sysinternals.com | unverified | unverified | unverified |
| `tools/Cleanmgr+` | Cleanmgr+ | 1.50.1300 | Builtbybel | unverified | unverified | unverified |
| `tools/CPUZ_3` | CPU-Z Application | 3, 0, 1, 0 | CPUID | unverified | unverified | unverified |
| `tools/CRU` | CRU | - | - | unverified | unverified | unverified |
| `tools/DeviceCleanup` | Device Cleanup Tool | 1,5,1,0 | Uwe Sieber - www.uwe-sieber.de | unverified | unverified | unverified |
| `tools/DevManView` | DevManView | 1.81 | NirSoft | unverified | unverified | unverified |
| `tools/Dism++` | Dism++ | 10.1.1002.1 | Chuyu Team | unverified | unverified | unverified |
| `tools/Display Driver Uninstaller` | Display Driver Uninstaller | 18.1.5.7 | Wagnardsoft | unverified | unverified | unverified |
| `tools/Everything` | Everything | 1.4.1.1032 | voidtools | unverified | unverified | unverified |
| `tools/Explorer++` | Explorer++ | 1.4.0.2293 | (C) 2005-2011 David Erceg | unverified | unverified | unverified |
| `tools/geek` | Geek-Uninstaller | 1.5.4.180 | Geek Uninstaller | unverified | unverified | unverified |
| `tools/GoInterruptPolicy` | GoInterruptPolicy | 1.9.0.0 | spddl | unverified | unverified | unverified |
| `tools/GPU-Z` | GPU-Z - Video card Information Utility | 2.70.0.0 | TechPowerUp (www.techpowerup.com) | unverified | unverified | unverified |
| `tools/HiBitUninstall` | HiBit Uninstaller | 4.0.10.0 | HiBitSoftware | unverified | unverified | unverified |
| `tools/HWiNFO` | Hardware Info Program for x64 (HWiNFO® 64) | 8.50-6020 | REALiX s.r.o. | unverified | unverified | unverified |
| `tools/LatencyMon` | LatencyMon | 7.31.0.0 | Resplendence Software Projects | unverified | unverified | unverified |
| `tools/memreduct` | Mem Reduct | 3.5.2 | Henry++ | unverified | unverified | unverified |
| `tools/MSI_util_v3` | MSI_util_v3 | 3.0.0.0 | Copyright © 2020 | unverified | unverified | unverified |
| `tools/mVolt+` | mVolt+ | 0.37 | mVolt+ | unverified | unverified | unverified |
| `tools/Network Latency View` | NetworkLatencyView | 1.77 | NirSoft | unverified | unverified | unverified |
| `tools/NVCleanstall` | NVCleanstall | 1.19.0.0 | TechPowerUp | unverified | unverified | unverified |
| `tools/nvidiaProfileInspector` | nvidiaProfileInspector | 3.0.2.1 | Copyright 2026 | unverified | unverified | unverified |
| `tools/nvidiaProfileInspector_UNLOCKED` | NVIDIA Profile Inspector | 2.4.0.1 | ©2025 by Orbmu2k | unverified | unverified | unverified |
| `tools/Process Explorer` | Process Explorer | 17.13 | Sysinternals - www.sysinternals.com | unverified | unverified | unverified |
| `tools/ProcessAffinityChanger` | Process Affinity Changer | 1.0.0.0 | Melody | unverified | unverified | unverified |
| `tools/Procmon64` | Sysinternals Procmon | 4.05 | Sysinternals - www.sysinternals.com | unverified | unverified | unverified |
| `tools/RadeonSoftwareSlimmer` | MahApps.Metro | 2.4.10.1 | MahApps | unverified | unverified | unverified |
| `tools/reset-all` | reset-all | - | - | unverified | unverified | unverified |
| `tools/restart64` | restart64 | - | - | unverified | unverified | unverified |
| `tools/SCEWIN` | Windows (R) Win 7 DDK driver | 10.0.10011.16384 | Windows (R) Win 7 DDK provider | unverified | unverified | unverified |
| `tools/Serviwin` | ServiWin | 1.71 | NirSoft | unverified | unverified | unverified |
| `tools/simplewall-3.8` | simplewall | 3.8.7 | Henry++ | unverified | unverified | unverified |
| `tools/Snappy Driver Installer Origin` | Snappy Driver Installer Origin | 1.12.2.742 | Glenn Delahoy | unverified | unverified | unverified |
| `tools/SystemInformer` | System Informer | 3.2.25011.2103 | Winsider Seminars & Solutions, Inc. | unverified | unverified | unverified |
| `tools/TCPView` | TcpView | 4.17 | Sysinternals - www.sysinternals.com | unverified | unverified | unverified |
| `tools/TestMem5` | TestMem5 | - | - | unverified | unverified | unverified |
| `tools/UsbTreeView` | UsbTreeView | 4,7,3,0 | Uwe Sieber - www.uwe-sieber.de | unverified | unverified | unverified |
| `tools/winntsetup` | WinNTSetup | 5.4.2.0 | JFX | unverified | unverified | unverified |
| `tools/WizTree64` | WizTree | 4.32.0.0 | Antibody Software Limited | unverified | unverified | unverified |
| `tools/y-cruncher` | oneAPI Threading Building Blocks (oneTBB) | 2021.13.0 | Intel Corporation | unverified | unverified | unverified |
| `vc-runtimes-aio` | Microsoft Visual C++ v14 Redistributable (x64) - 14.51.36247 | 14.51.36247.0 | Microsoft Corporation | unverified | unverified | unverified |

Why some groups are marked `uncertain`:

- `community-power-plans`: community power plans, license uncertain (owner decision: out of Git).
- `hidusbf`: third-party driver package, redistribution uncertain.
- `hosts-lists`: hosts block lists, source/license uncertain (owner decision: out of Git).
- `open-shell-skin`: third-party skin, license uncertain (owner decision: out of Git).

## Not in the image, fetched on demand

- `rw-everything` (RW-Everything 1.7.0.0, `Rw.exe`): not shipped. The KOS Toolbox option *USB interrupt moderation off* installs it only after the user asks, and only when the file matches the SHA-256 pinned in `RwPackage` and in the `onDemand` section of `manifests/dependencies.json`. The download URL is empty until it is verified against the vendor page; until then the file is placed by hand. Its driver (RwDrv.sys) is on Microsoft's vulnerable driver blocklist, so the option checks the blocklist, Smart App Control, VBS and memory integrity first.

## In Git, with their license

| Path | What | License |
|---|---|---|
| `toolbox/src/KosToolbox.Core/SystemInfo/PawnIO/` (`IntelMSR.bin`, `AMDFamily17.bin`) | PawnIO.Modules 0.2.11, signed modules embedded in the toolbox as PawnIO's documentation asks; source at github.com/namazso/PawnIO.Modules | LGPL-2.1 (`COPYING` in the same folder) |
| `image/src/ProgramData/TheKOS/bin/2/PhotoViewer-FTA.ps1` | File type association helper derived from Danysys's work | MIT (`PhotoViewer-FTA-LICENSE.txt` beside it) |
| `image/src/Windows/co.pow` | KOS's own desktop power plan (a binary `powercfg` export). First-party work, listed in `manifests/dependencies.json` under `firstParty`, not under `dependencies` | MIT (this repository) |
| `image/src/ProgramData/TheKOS/Setup/**/credits to ...` | Empty marker files that credit the people whose tweaks inspired some scripts | - |

## Not yet classified

The toolbox also downloads some programs at run time from their vendors or from public release pages (see `toolbox/src/KosToolbox.Core/Setup/SetupCatalog.cs` and the Debloat and Drivers code). Those downloads are not part of this repository and are not listed above; documenting and pinning each of them belongs to the dependency-manifest work of Phase 2.
