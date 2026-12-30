<p align="center">
  <img src="toolbox/src/KosToolbox/Assets/kos-toolbox.png" width="96" alt="KOS icon" />
</p>

<h1 align="center">KOS</h1>

<p align="center">
  A customized Windows 11 for gaming (low latency, privacy) and the native Windows tools that go with it.<br />
  WPF · .NET 8 · C++ · x64 · no telemetry · every change reads the real system state before and after.
</p>

> [!WARNING]
> KOS changes Windows deeply: services, policies, drivers, security mechanisms and hardware clocks. Try it in a virtual
> machine or on a test PC first, keep a backup, and read what a change does before you apply it.

## What is here

| Folder | What | Docs |
|---|---|---|
| [`toolbox/`](toolbox/README.md) | **KOS Toolbox**: tweaks, startup, power, services, devices, BIOS, NVIDIA GPU, cleanup, network, app installer, peripherals | [docs/toolbox.md](docs/toolbox.md) |
| `toolbox/src/KosFirewall` | **KOS Firewall**: allow-list firewall on the Windows Filtering Platform, hosts editor | [docs/firewall.md](docs/firewall.md) |
| `toolbox/apo` | **KOS Equalizer**: per-device equalizer as an audio effect (KOS Toolbox's Audio › Equalizer tab) | [docs/equalizer.md](docs/equalizer.md) |
| [`governor/`](governor/README.md) | **KOS Governor** and **KOS Engine** (tray): process rules, gamemode, network killswitch, GPU fan curve | [docs/governor.md](docs/governor.md) |
| `shell/` | **KOS Shell** (C++): transparent taskbar, dark mode for Windows' own programs. Off by default | [docs/shell.md](docs/shell.md) |
| `shell/photos` | **KOS Photos** (C++): a photo viewer that draws on a photo and removes its metadata. Listed in "Open with"; it never makes itself the default app | [docs/photos.md](docs/photos.md) |
| `shell/video` | **KOS Video** (C++): a video player that cuts a video, removes its sound and removes its metadata. Listed in "Open with"; it never makes itself the default app | [docs/video.md](docs/video.md) |
| `shell/tasks` | **KOS Tasks** (C++): a task manager. What uses the processor, the memory and the graphics card, by app or as a tree, with charts. Ends, suspends and tunes processes, shows their details, the services and what starts with Windows, and needs no administrator rights. It can open in place of Windows' Task Manager | [docs/tasks.md](docs/tasks.md) |
| `shell/couch` | **KOS Couch** (C++): couch mode, a full screen used with a controller to open your games and change the sound, the gamemode and the power. Off by default | [governor/README.md](governor/README.md) |
| `phone/` | **KOS phone app** (Android): the PC's readings, gamemode and profile from the phone, over KOS Engine's phone API (off by default, local network only) | [docs/phone-app.md](docs/phone-app.md), [docs/phone-api.md](docs/phone-api.md) |
| `installer/` | The online installer (Inno Setup) and the release script | |
| `image/` | The scripts, presets and checks of the KOS Windows image | [docs/image.md](docs/image.md), [docs/building.md](docs/building.md), [docs/security-profiles.md](docs/security-profiles.md) |
| `manifests/` | Third-party programs the image uses: official URL, version, SHA-256, license (they are not in Git) | [THIRD-PARTY.md](THIRD-PARTY.md) |
| `builder/` | **KOS Builder** (in progress): builds the KOS ISO by running the image engine (`image/building`); today its preflight checks | [docs/building.md](docs/building.md) |
| `data/`, `scripts/` | Shared data (tweak catalog, verified Windows builds), developer tools | [data/README.md](data/README.md) |

## Screenshots

Real captures of the apps, the same ones KOS Toolbox shows in its "What's new" window.

| | |
|---|---|
| <img src="toolbox/src/KosToolbox/Assets/WhatsNew/toolbox.png" width="400" alt="KOS Toolbox" /><br />KOS Toolbox | <img src="toolbox/src/KosToolbox/Assets/WhatsNew/start.png" width="400" alt="KOS Start" /><br />KOS Start |
| <img src="toolbox/src/KosToolbox/Assets/WhatsNew/bar.png" width="400" alt="KOS Bar" /><br />KOS Bar | <img src="toolbox/src/KosToolbox/Assets/WhatsNew/games.png" width="400" alt="Games" /><br />Games |
| <img src="toolbox/src/KosToolbox/Assets/WhatsNew/peripherals.png" width="400" alt="Peripherals" /><br />Peripherals | <img src="toolbox/src/KosToolbox/Assets/WhatsNew/equalizer.png" width="400" alt="Equalizer" /><br />Equalizer |
| <img src="toolbox/src/KosToolbox/Assets/WhatsNew/governor.png" width="400" alt="KOS Governor and KOS Engine" /><br />KOS Governor and KOS Engine | <img src="toolbox/src/KosToolbox/Assets/WhatsNew/diagnose.png" width="400" alt="Diagnose" /><br />Diagnose |
| <img src="toolbox/src/KosToolbox/Assets/WhatsNew/firewall.png" width="400" alt="KOS Firewall" /><br />KOS Firewall | <img src="toolbox/src/KosToolbox/Assets/WhatsNew/safety.png" width="400" alt="Safety and updates" /><br />Safety and updates |

## Install

There is no ready-made KOS ISO to download: Microsoft's license terms don't let a third party distribute Windows or a
modified copy of its media. You build your own from Microsoft's official media ([docs/building.md](docs/building.md)) and
activate Windows with your own license. The apps install on any Windows 11.

**There is no release yet**: no `KOS-Setup.exe` and no tag have been published. For now the apps are built from the source
([Build and test](#build-and-test)). Once there is a release, you will download **`KOS-Setup.exe`** from the repository's
releases page and run it. It is an online installer: you pick the parts, it downloads only those, checks each file's SHA-256 and the signature of its release
manifest, and installs to `C:\Program Files\KOS` and `C:\ProgramData\TheKOS`. It is not code-signed yet, so SmartScreen warns
first. Details: [docs/toolbox.md](docs/toolbox.md#installing).

## Build and test

You need the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) (and, for KOS Shell and the engine's native
publish, Visual Studio 2022 Build Tools with the C++ workload).

```powershell
dotnet test toolbox/tests/KosToolbox.Core.Tests
dotnet test governor/tests/KosGovernor.Core.Tests
dotnet build toolbox/src/KosToolbox -c Release
```

The third-party programs the image needs are not in Git. `scripts/restore-dependencies.ps1 -Download` fetches them from
their vendors (or `-Source <folder>` from a copy) and checks every SHA-256 against `manifests/dependencies.json`. How we test (levels L1 to L4, VMs): [docs/testing.md](docs/testing.md). How the code is laid out: [docs/architecture.md](docs/architecture.md).

## Contributing, security, license

[CONTRIBUTING.md](CONTRIBUTING.md) · [SECURITY.md](SECURITY.md) · [Code signing (unsigned)](docs/code-signing.md) · [MIT License](LICENSE) (third-party software keeps its own
terms: [THIRD-PARTY.md](THIRD-PARTY.md)). KOS is not affiliated with or endorsed by Microsoft.
