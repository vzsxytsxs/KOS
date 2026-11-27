# Network calls

KOS has no telemetry. This page lists every host the KOS programs and the image scripts can contact, why, what is sent and how what comes back is checked. A test (`NetworkDocTests`) fails when a host appears in the source and is missing here, so the list cannot drift; a new call is documented in the same change.

Nothing runs by itself in the background: the Toolbox contacts a host only when its page is opened or a button is pressed, KOS Governor, KOS Engine, KOS Firewall, KOS Equalizer and KOS Shell make no requests, and the update check (Phase 2 item 3) will be opt-in.

## What the Toolbox downloads and runs: the download manifest

Everything the Toolbox downloads **and installs or runs** (Setup page programs, the Chocolatey bootstrap, Discord's OpenAsar and Vencord installer, the OBS theme) is listed in [`manifests/downloads.json`](../manifests/downloads.json), which is embedded in the Toolbox. An entry is **available only with**:

- an `https` link that does not obviously move (the Toolbox refuses a link with `/main/`, `/master/`, `latest`, `nightly` or `current` in it; this is a heuristic, the hash is the guarantee),
- the **SHA-256** of the file, checked on the final file before anything opens or unpacks it (a file that does not match is deleted),
- the **Authenticode publisher** expected on what runs (a Setup program with a different signer is refused).

An entry missing any of them is shown as unavailable, with the reason, and **no request is made**. Nothing is guessed: fields stay empty until someone verifies them against the vendor's page. Artifacts that have no signature to check (the programs the catalog marks as unsigned by their developer, SpotX's script, OpenAsar, Vencord's installer, the OBS theme) cannot name a publisher and so stay unavailable for good unless the design changes. Today **no entry is pinned**, so none of these downloads is available; the list of what is missing is `manifests/downloads.json` itself (`null` fields), plus every program that installs through Chocolatey, whose community packages cannot be verified at all.

| Host | What | Notes |
|---|---|---|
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

Hosts that only appear in the answers of the services above (NVIDIA's `download.nvidia.com`, Microsoft's download and delivery hosts, the place `aka.ms` redirects to) are contacted too; the Setup program's `aka.ms` link is covered below. `choco outdated`, which asks Chocolatey's community feed, is no longer run (the Chocolatey programs are unavailable).

Calls the Toolbox used to make and no longer does: the NVIDIA card name from `pci.ids` on a branch of a third-party repository, the newest-release lookups through the GitHub and winget APIs, and the NVIDIA profiles downloaded from the owner's GitHub (now embedded and pinned, see `Gpu\NipProfiles.cs`).

## KOS Setup (the online installer)

| Host | Why | How it is checked |
|---|---|---|
| `github.com` (`/<repo>/releases/latest/download/`) | Reads `kos-release.ini` and downloads the release files | The manifest is signed (`kos-release.ispublickey`, an ISSig signature) and every file is checked against the SHA-256 in it; only the signed manifest is read from a moving place. `/SOURCE=` may point to another `https` place; the signature still applies. |
| `aka.ms` (Microsoft's .NET 8 Desktop Runtime link) | Installs the runtime the apps need when it is missing | The file must be signed by Microsoft (Authenticode); **no pinned hash**. |

## The image (the scripts that run while the Windows image is set up)

| Host | Script | Why | Checked |
|---|---|---|---|
| `product-details.mozilla.org`, `releases.mozilla.org`, `ftp.mozilla.org`, `addons.mozilla.org` | `Setup\1-Install-Browser\Firefox Installer.ps1` | Downloads Firefox's installer (over https, with TLS 1.2, since Phase 2 item 2) and the uBlock Origin and FastForward add-ons | The installer's SHA-512 against `SHA512SUMS` from Mozilla; the script stops on a mismatch. The uBlock Origin add-on link is a moving `latest` one: Mozilla's add-on signature is what protects it. |
| `filters.adtidy.org`, `gitlab.com`, `hg.adblockplus.org`, `raw.githubusercontent.com`, `www.i-dont-care-about-cookies.eu`, `google.com` | Browser policy scripts and `BrowserPolicies.Data.cs` | Filter-list addresses and search-engine settings written into the browsers' policies: the **browser** (uBlock Origin) fetches them, the Toolbox and the scripts never do | Not applicable. |

## Not network calls

These addresses appear in the sources only as XML namespace names, credits or notes: `schemas.microsoft.com`, `www.w3.org`, `docs.oasis-open.org` and `www.microsoft.com` (SOAP and XAML namespaces), `youtu.be`, `ctfmon.vercel.app`, `bitsum.com`, `community.spiceworks.com`, `docs.microsoft.com`, `social.technet.microsoft.com` and `privacy.sexy` (comments and credits in image scripts), and the developer tools in `scripts\vm` (`server.py` listens only on the VMware host-only address `192.168.235.1` and exists only in test VMs).

## Maintaining the manifest

To make a download available: take the vendor's **versioned** link, download it yourself, check it against the vendor's page, record its SHA-256 (`Get-FileHash -Algorithm SHA256`), its size and its signer (`Get-AuthenticodeSignature`, the certificate's simple name) in `manifests/downloads.json`, and record the version. The Toolbox build then offers it. Do not copy a hash from the download you just made without comparing it with the vendor.
