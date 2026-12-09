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
| `shell/` | **KOS Shell** (C++): transparent taskbar, dark mode for classic apps. Off by default | [docs/shell.md](docs/shell.md) |
| `phone/` | **KOS phone app** (Android): the PC's readings, gamemode and profile from the phone, over KOS Engine's phone API (off by default, local network only) | [docs/phone-app.md](docs/phone-app.md), [docs/phone-api.md](docs/phone-api.md) |
| `installer/` | The online installer (Inno Setup) and the release script | |
| `image/` | The scripts, presets and checks of the KOS Windows image | [docs/image.md](docs/image.md), [docs/building.md](docs/building.md), [docs/security-profiles.md](docs/security-profiles.md) |
| `manifests/` | Third-party programs the image uses: official URL, version, SHA-256, license (they are not in Git) | [THIRD-PARTY.md](THIRD-PARTY.md) |
| `builder/` | **KOS Builder** (in progress): builds the KOS ISO by running the image engine (`image/building`); today its preflight checks | [docs/building.md](docs/building.md) |
| `data/`, `scripts/` | Shared data (tweak catalog, verified Windows builds), developer tools | [data/README.md](data/README.md) |

## Screenshots

**TODO:** no screenshots have been taken yet. The placeholders below say what goes where (images will live in `docs/assets/`).

| | |
|---|---|
| TODO: KOS Toolbox, Home page | TODO: KOS Toolbox, Windows tweaks (with the KOS default and a restore button) |
| TODO: KOS Governor, process rules and gamemode | TODO: KOS Firewall, allow-list and event log |

## Install

There is no ready-made KOS ISO to download: Microsoft's license terms don't let a third party distribute Windows or a
modified copy of its media. You build your own from Microsoft's official media ([docs/building.md](docs/building.md)) and
activate Windows with your own license. The apps install on any Windows 11:

Download **`KOS-Setup.exe`** from the [latest release](https://github.com/vzsxytsxs/KOS/releases/latest) and run it. It is an
online installer: you pick the parts, it downloads only those, checks each file's SHA-256 and the signature of its release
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
their vendors (or `-Source <folder>` from a copy) and checks every SHA-256 against `manifests/dependencies.json`. How we test (levels L1 to L4, VMs): [docs/testing.md](docs/testing.md).

## Contributing, security, license

[CONTRIBUTING.md](CONTRIBUTING.md) · [SECURITY.md](SECURITY.md) · [Code signing (unsigned)](docs/code-signing.md) · [MIT License](LICENSE) (third-party software keeps its own
terms: [THIRD-PARTY.md](THIRD-PARTY.md)). KOS is not affiliated with or endorsed by Microsoft.
