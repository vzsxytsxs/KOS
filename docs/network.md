# Network calls

KOS has no telemetry. This page lists every host the KOS programs and the image scripts can contact, why, what is sent and how what comes back is checked. A test (`NetworkDocTests`) fails when a host appears in the source and is missing here, so the list cannot drift; a new call is documented in the same change.

Nothing runs by itself in the background: the Toolbox contacts a host only when its page is opened or a button is pressed, KOS Governor, KOS Engine, KOS Firewall, KOS Equalizer and KOS Shell make no requests, and the update check is opt-in (see below).

## What the Toolbox downloads and runs: the download manifest

Everything the Toolbox downloads **and installs or runs** (Setup page programs, the Chocolatey bootstrap, Discord's OpenAsar and Vencord installer, the OBS theme) is listed in [`manifests/downloads.json`](../manifests/downloads.json), which is embedded in the Toolbox. An entry is **available only with**:

- an `https` link that does not obviously move (the Toolbox refuses a link with `/main/`, `/master/`, `latest`, `nightly` or `current` in it; this is a heuristic, the hash is the guarantee),
- the **SHA-256** of the file, checked on the final file before anything opens or unpacks it (a file that does not match is deleted),
- the **Authenticode publisher** expected on what runs (a Setup program with a different signer is refused).

An entry missing any of them is shown as unavailable, with the reason, and **no request is made**. Nothing is guessed: fields stay empty until someone verifies them against the vendor's page. Artifacts that have no signature to check (the programs the catalog marks as unsigned by their developer, SpotX's script, OpenAsar, Vencord's installer, the OBS theme) cannot name a publisher and so stay unavailable for good unless the design changes. The pinned entries are the browsers, the game runtimes and two tools (below); the list of what is missing is `manifests/downloads.json` itself (`null` fields), plus every program that installs through Chocolatey, whose community packages cannot be verified at all.

| Host | What | Notes |
|---|---|---|
| `download-installer.cdn.mozilla.net`, `github.com` (Brave's releases), `dl.librewolf.net` | Setup › Browsers and the first-boot assistant: Firefox, Brave and LibreWolf installers | Pinned: versioned link, SHA-256 and publisher (Mozilla Corporation; Brave Software, Inc.; OSSign (Scheibling Consulting AB)). Only when you pick the browser. |
| `download.microsoft.com`, `download.visualstudio.microsoft.com` | Setup › Game runtimes and the first-boot assistant: Microsoft's Visual C++ 2005-2022 runtime installers and the DirectX June 2010 runtime | Pinned: Microsoft's versioned links, SHA-256, publisher Microsoft Corporation. The DirectX package is unpacked to a new folder first and its `DXSETUP.exe` must be signed by Microsoft before it runs. KOS doesn't ship these in the image (their license doesn't clearly allow it). |
| `builds.dotnet.microsoft.com` | Setup › Tools: the .NET 8 Desktop Runtime; and the image at first boot (`bin\3\dotnet-runtime.ps1`, run by RunOnce and, if that failed, at the next sign-in after you agree), because KOS Toolbox, Governor, Firewall and Equalizer need it and its license doesn't let the image carry it | Pinned: Microsoft's versioned link, SHA-256 and publisher (".NET", of Microsoft Corporation). The image script checks the size, the SHA-256 and the Authenticode signer (".NET", exactly) before it runs the installer, and reads the runtime back after. |
| `www.voidtools.com`, `github.com` (System Informer's releases) | Tools › Get tools: Everything and System Informer | Pinned zips, downloaded by the elevated Toolbox into the tools folder: SHA-256 of the zip, unpacked into a new folder (entries outside it refused), the program must carry the pinned publisher's signature, then the folder is moved into place. |
| `www.cpuid.com`, `www.wagnardsoft.com`, `www.resplendence.com`, `www.hwinfo.com`, `www.techpowerup.com`, `learn.microsoft.com`, `diskanalyzer.com`, `testmem.tz.ru`, `www.numberworld.org`, `www.monitortests.com`, `www.uwe-sieber.de`, `explorerplusplus.com`, `www.nirsoft.net`, `www.hibitsoft.ir`, `geekuninstaller.com`, `www.glenn.delahoy.com`, `msfn.org`, `www.speedguide.net`, `bitsum.com`, `systeminformer.sourceforge.io`, `github.com` | Tools › Get tools: the official pages of the tools KOS doesn't pin | **No request by the Toolbox**: the button opens the page in your browser and you download the tool yourself. |
| `discord.com`, `download.scdn.co`, `downloader.battle.net`, `lol.secure.dyn.riotcdn.net`, `rzr.to` | Setup installers (Discord PTB and Development, Spotify, Battle.net, Riot Client, Razer Synapse) | Vendor links that always serve the latest installer: unavailable until a versioned link and its SHA-256 are pinned. |
| `raw.githubusercontent.com` | SpotX's `run.ps1` (Spotify patch) | A script from a branch, run with the execution policy bypassed: unavailable (a script has no signer). |
| `github.com` | OpenAsar (`app.asar`), Vencord's `VencordInstallerCli.exe`, and the GitHub releases Setup apps used to resolve | OpenAsar and Vencord are unsigned: unavailable. The Toolbox no longer asks GitHub or winget which release is newest. |
| `obsproject.com` | OBS theme Fluent Dark (Grey) | A theme file from a forum page that serves its latest version: unavailable. |

## Calls that stay (vendor metadata, signed or checked downloads)

| Host | Called by | Why | What is sent | How what comes back is checked |
|---|---|---|---|---|
| `www.nvidia.com`, `gfwsl.geforce.com` | GPU › Driver (`NvidiaDriver`) | Finds the newest NVIDIA drivers for the card and downloads the one you choose | The GPU's name and PCI device id, laptop or desktop, Game Ready or Studio | The downloaded driver must be signed by NVIDIA (Authenticode, publisher pinned) before it is opened; **no KOS-pinned hash** (NVIDIA publishes none that the lookup returns). |
| `www.catalog.update.microsoft.com` and Microsoft's download servers | Devices › Bluetooth driver (`BluetoothDriver`) | Searches the Microsoft Update Catalog for a driver by hardware id and downloads the `.cab` | The device's hardware id | Microsoft's SHA-256 from the catalog page, and the Microsoft signature, before it is used. |
| `storeedgefd.dsx.mp.microsoft.com`, `displaycatalog.mp.microsoft.com`, `fe3.delivery.mp.microsoft.com` | Install › Microsoft Store (`StoreDownloader`) | Searches the Store, reads a product and downloads its packages | The search text, a product id and a locale | The Store's own digest of each package (SHA-256 when the service gives one, otherwise SHA-1) before it is used; the package links are plain `http` (a download from `download.windowsupdate.com`-style delivery hosts the service names) and only the digest protects them; **no KOS-pinned hash**. |
| `www.nvidia.com`, `www.amd.com`, `www.intel.com`, `apps.microsoft.com`, `github.com` (Toolbox author page) | Links in the Toolbox | Open in your browser; the Toolbox makes no request | Nothing | Not applicable. |
| `1.1.1.1`, `8.8.8.8` and any host you type | Latency › Ping | ICMP echo to measure latency | An ICMP echo | Not applicable. |
| Windows Update servers | Windows Update page | The page uses Windows' own Update Agent API: the traffic is Windows', not the Toolbox's | Windows' own | Windows' own. |
| `time` servers `0.pool.ntp.org` … `3.pool.ntp.org` | `startuptweaks.cmd` in the image (`w32tm /manualpeerlist`) | Windows' clock sync when the setting is on | Windows' own NTP | Windows' own. |

Hosts that only appear in the answers of the services above (NVIDIA's `download.nvidia.com`, Microsoft's download and delivery hosts, the place `aka.ms` redirects to) are contacted too; KOS Setup is covered below. `choco outdated`, which asks Chocolatey's community feed, is no longer run (the Chocolatey programs are unavailable).

Calls the Toolbox used to make and no longer does: the NVIDIA card name from `pci.ids` on a branch of a third-party repository, the newest-release lookups through the GitHub and winget APIs, and the NVIDIA profiles downloaded from the owner's GitHub (now embedded and pinned, see `Gpu\NipProfiles.cs`).

## KOS Builder (Windows media, only when you click Download)

| Host | Why | What is sent | How what comes back is checked |
|---|---|---|---|
| `fe3.delivery.mp.microsoft.com` (`/UpdateMetadataService/updates/search/v1/bydeviceinfo`) | *Latest*: asks Windows Update for the Media Creation Tool's current catalog, as the tool itself does | A fixed product and device description (Windows 11 x64 Pro, retail, `US`), nothing about the PC | The answer must name `products.cab` on a `*.delivery.mp.microsoft.com` host with a 32-byte SHA-256. |
| `*.delivery.mp.microsoft.com` (the `products.cab` link from that answer, plain `http`) | Downloads the catalog (about 45 KB) | The request itself | Its SHA-256 must be the one Windows Update gave, and it must carry a valid Authenticode signature by `Microsoft Corporation`; it is then expanded with `expand.exe`. |
| `download.microsoft.com` (`products.xml` of the Download Center's *products_25H2*) | *25H2*: Microsoft's 25H2 catalog (about 1.6 MB, `https`) | The request itself | The XML carries no signature: its SHA-256 is pinned in KOS Builder (the catalog is frozen), so any other file is refused; read with a 32 MB limit. |
| `dl.delivery.mp.microsoft.com` (the ESD link in the catalog, plain `http`) | Downloads the Windows 11 ESD for the chosen language (5-7 GB) into `%ProgramData%\TheKOS\Builder\media` (administrators only) | The request itself | Only Pro x64 entries in en-US or pt-BR with a 64-digit SHA-256 and a Microsoft download host are used; reading stops at the catalog's size, and the file is kept only if its size and SHA-256 are the catalog's, otherwise deleted. `esd-to-base.ps1` checks the SHA-256 again through a handle nobody can write while DISM reads it. |

Every answer must still come from a Microsoft download host after any redirect. Catalogs, ESDs and the engine's result files stay in `%ProgramData%\TheKOS\Builder` (born admin-only, links refused). The Windows 11 download page on microsoft.com is not used: it asks for an anti-automation step before it hands out links. KOS Builder makes no other request (the preflight and the build are local).

## KOS Setup (the online installer)

| Host | Why | How it is checked |
|---|---|---|
| `github.com` (`/<repo>/releases/latest/download/`) | Reads `kos-release.ini` and downloads the release files | The manifest is signed (`kos-release.ispublickey`, an ISSig signature) and every file is checked against the SHA-256 in it; only the signed manifest is read from a moving place. `/SOURCE=` may point to another `https` place; the signature still applies. |
| The versioned .NET 8 Desktop Runtime link that the signed manifest lists (`[runtime]`; Microsoft's own host) | Installs the runtime the apps need when it is missing | The link, the file's SHA-256 and the exact signer come from the signed manifest; the download is checked against the SHA-256 and the signature against the exact signer (not a substring). A release that lists no runtime installs none: Setup tells the user to install it. The `aka.ms` redirector is no longer used. |

## KOS updates (opt-in)

Off until the user turns it on: Home shows a card on the first run (*Turn on* / *Not now*; no window pops up, and nothing is requested until it is answered) and the answer is remembered (Settings › *Check for KOS updates*). With it on the check runs when the Toolbox opens, at most every twelve hours; *Check now* in Settings always works, because it is the user's own click. Nothing is installed by the check.

| Host | What | Sent | How it is checked |
|---|---|---|---|
| `github.com` (`/vzsxytsxs/KOS/releases/latest/download/`) | `kos-release.ini` and `kos-release.ini.issig` (a few KB each, read with a size limit and a 60 s limit) | The request itself: GitHub sees the address, as for any download; nothing about the PC | The `.issig` is Inno Setup's ISSig v2 signature (ECDSA P-256) by the KOS release key, which is embedded in the Toolbox build (`installer\kos-release.ispublickey`): a manifest that was altered, signed by another key or for another file is refused and nothing of it is used. An older or equal release is never offered. |
| `github.com` (same place) | `KOS-Setup.exe`, only when the user clicks *Update* (an elevated job that checks the signed manifest again, refuses unless it still offers the version the user saw, and downloads into the administrators-only folder) | The request itself | **`KOS-Setup.exe` has no Authenticode signature**: it is trusted only by the SHA-256 (and size) in the signed manifest. A `KOS-Setup.exe` downloaded by hand is not checked until it runs and reads its own signed manifest. KOS Setup's wizard then shows what it will install and waits for the click; it checks every part's SHA-256 against the same manifest. |

KOS Setup deletes `TheKOS Updater.cmd`, `nvidia_tool.cmd` and `bin\update.cmd` on an update (the old updater ran a script fetched from a moving branch as administrator) and locks `TheKOS` itself and its `bin`, `Setup` and `tools` folders so that only SYSTEM and Administrators can write there (by SID, in any language; nothing under it stays writable by users: the normal Toolbox logs to the user's own `%LocalAppData%\KOS\Toolbox\Logs`; on a PC where an older version made `Logs\Toolbox`, KOS Setup removes its old Users modify entry (that one folder, no recursion) only when `Logs` and `Logs\Toolbox` are not links and belong to the Administrators group or SYSTEM, and otherwise leaves it and says so in the setup log; the elevated apps log to `ElevatedLogs`, which Setup refuses to touch if it is a link or a user's, and the uninstaller deletes a log tree, and each folder of a non-KOS install's `TheKOS`, only after a tree check: every folder in it owned by SYSTEM, Administrators or TrustedInstaller (files may be a user's), no link or hard link, and no folder that Users, Authenticated Users or Everyone can still write, add to or delete in; what fails stays in place and the setup log names it); it refuses to touch a folder that is a link or not owned by SYSTEM or Administrators, and refuses the whole install if anything inside `bin`, `Setup` or `tools` is a link, or a file or folder that isn't owned by SYSTEM, Administrators or TrustedInstaller (the refusal names the entry; anything that is a link under `TheKOS` at all stops the lock of the root), and the first entry that stopped it is named in the message (checked after the folder is locked, before any recursive permission change, and again after it; a file a user dropped is never given to the Administrators, because the Toolbox trusts files they own), and deletes a legacy file only inside a folder that exists and was checked just before (an existing folder of the Administrators can't be replaced by a user; an absent one has nothing to delete). Tested on an English Windows only. An image from before this still has the old files until KOS Setup runs once.

## The image (the scripts that run while the Windows image is set up)

| Host | Script | Why | Checked |
|---|---|---|---|
| `product-details.mozilla.org`, `releases.mozilla.org`, `ftp.mozilla.org`, `addons.mozilla.org` | `Setup\1-Install-Browser\Firefox Installer.ps1` | Downloads Firefox's installer (over https, with TLS 1.2, since Phase 2 item 2) and the uBlock Origin and FastForward add-ons | The installer's SHA-512 against `SHA512SUMS` from Mozilla; the script stops on a mismatch. The uBlock Origin add-on link is a moving `latest` one: Mozilla's add-on signature is what protects it. |
| `filters.adtidy.org`, `gitlab.com`, `hg.adblockplus.org`, `raw.githubusercontent.com`, `www.i-dont-care-about-cookies.eu`, `google.com` | Browser policy scripts and `BrowserPolicies.Data.cs` | Filter-list addresses and search-engine settings written into the browsers' policies: the **browser** (uBlock Origin) fetches them, the Toolbox and the scripts never do | Not applicable. |

## Building the image (developer tool, only when you run it)

`scripts\restore-dependencies.ps1 -Download` puts the third-party files of the image back from their vendors, as listed in `manifests\dependencies.json`: `www.7-zip.org`, `www.sordum.org`, `www.nirsoft.net` and `github.com` (release assets of ViVeTool, Microsoft Edit, PresentMon, Open-Shell, NVIDIA Profile Inspector and Radeon Software Slimmer). `https` only; each download's size and SHA-256 must match the manifest before anything is unpacked, only the zip entries the manifest names are taken, and every file placed is checked against its own SHA-256. It fails closed: a mismatch places nothing and counts as a problem (non-zero exit). DeviceCleanupCmd's author doesn't allow automated downloads, so the script prints its page and you download it by hand. The script sends nothing but the requests themselves. `Setup\6-Misc\Explorer Patcher.cmd` in the image only opens `github.com/valinet/ExplorerPatcher/releases` in the browser when ExplorerPatcher isn't installed; it downloads nothing.

## Not network calls

These addresses appear in the sources only as XML namespace names, credits or notes: `schemas.microsoft.com`, `www.w3.org`, `docs.oasis-open.org` and `www.microsoft.com` (SOAP and XAML namespaces), `youtu.be`, `ctfmon.vercel.app`, `bitsum.com`, `community.spiceworks.com`, `docs.microsoft.com`, `social.technet.microsoft.com` and `privacy.sexy` (comments and credits in image scripts), and the developer tools in `scripts\vm` (`server.py` listens only on the VMware host-only address `192.168.235.1` and exists only in test VMs).

## Maintaining the manifest

To make a download available: take the vendor's **versioned** link, download it yourself, check it against the vendor's page, record its SHA-256 (`Get-FileHash -Algorithm SHA256`), its size and its signer (`Get-AuthenticodeSignature`, the certificate's simple name) in `manifests/downloads.json`, and record the version. The Toolbox build then offers it. Do not copy a hash from the download you just made without comparing it with the vendor.
