# Architecture

How the repository is laid out, which project uses which, and the conventions the code follows. The user-facing side of each
app is in its own doc ([toolbox](toolbox.md), [governor](governor.md), [firewall](firewall.md), [shell](shell.md), [building](building.md));
how changes are tested is in [testing.md](testing.md).

## Folders

| Folder | What |
|---|---|
| `toolbox/` | **KOS Toolbox** (WPF, .NET 8). It reopens itself as administrator to change the system. Also **KOS Firewall** (`src/KosFirewall`): a single-page app on the Toolbox's window, always administrator, installed to `KOS\firewall`. **KOS Equalizer** is the Toolbox's Audio › Equalizer tab (`KosToolbox.exe --equalizer`); its audio effect `KosEqApo.dll` (C++, `toolbox/apo`, `build.cmd`) is published beside `KosToolbox.exe`. |
| `governor/` | **KOS Governor** (process rules, gamemode, GPU fan curve) and **KOS Engine** (`src/KosGovernor.Engine`, `KosEngine.exe`, Native AOT, the tray). |
| `shell/` | **KOS Shell** (`KosShell.dll`), **KOS Start** (`start/`), **KOS Replay** (`replay/`), **KOS Bar** (`bar/`), **KOS Clip** (`clip/`, the clipboard history) and **KOS Couch** (`couch/`, couch mode), all C++, built by `shell\build.cmd` into `shell\bin`. Each has a small `*Core.dll` that the xUnit tests load. |
| `builder/` | **KOS Builder** (WPF): runs the image build (`image/building/build.ps1`). |
| `installer/` | The online installer (`KOS-Setup.iss`, Inno Setup), the release script (`build-release.ps1`) and the signed release manifest's checks. |
| `image/` | The Windows image: `building/` (`build.ps1` and its steps), `src/` (what is copied into the image; `Windows/RunOnce.cmd` calls the modules `ProgramData/TheKOS/bin/2/RunOnce/NN-name.cmd` in order), `tests/` (`verify-iso.ps1`). Installed to `C:\ProgramData\TheKOS`. |
| `data/` | Tweak and image data that code is generated from ([data/README.md](../data/README.md)). |
| `phone/` | The Android app ([phone-app.md](phone-app.md)). |
| `manifests/` | Third-party programs: `dependencies.json` (official URL, version, SHA-256, license) and `downloads.json`. They are not in Git. |
| `scripts/` | Repository checks run by CI (`check-repo.ps1`, `check-links.ps1`, `check-empty-catch.ps1`), `restore-dependencies.ps1`, and developer tools. |

Each .NET app has the same shape: `src/<App>` (the WPF app), `src/<App>.Core` (the logic, no UI) and `tests/<App>.Core.Tests` (xUnit),
plus `tests/<App>.App.Tests` for the view models.

## Which project references which

```
KosToolbox.Core          (no project references: the shared logic, texts and catalog)
KosToolbox.Wpf           (no project references: the shared WPF base: MVVM types, Motion, small controls)
KosGovernor.Core      -> KosToolbox.Core
KosGovernor.Engine    -> KosGovernor.Core
KosGovernor           -> KosGovernor.Core, KosToolbox.Wpf
KosToolbox            -> KosToolbox.Core, KosToolbox.Wpf, KosGovernor.Core
KosFirewall           -> KosToolbox, KosToolbox.Wpf        (it runs on the Toolbox's window)
KosBuilder.Core       -> KosToolbox.Core
KosBuilder            -> KosBuilder.Core, KosToolbox, KosToolbox.Wpf
```

Each `*.Core.Tests` project references its Core; `KosToolbox.App.Tests` references KosToolbox and KosFirewall, `KosGovernor.App.Tests`
KosGovernor and `KosBuilder.App.Tests` KosBuilder. The solutions are `toolbox/KosToolbox.sln`, `governor/KosGovernor.sln` and
`builder/KosBuilder.sln`.

**KOS Engine** is compiled with Native AOT. Its windows are plain Windows API, never WPF, and the code it reaches can't use
reflection-based JSON, COM or `dynamic` (JSON goes through the source-generated `GovernorJson`/`KosJson` contexts).

## Build, test, publish

The [README](../README.md#build-and-test) has the commands. CI (`.github/workflows/ci.yml`) builds the three solutions in Release
with `-p:WarningsAsErrors=NU1903`, compiles the engine with Native AOT once, builds `shell\build.cmd`, and runs the six test projects
and the phone app's JVM tests. The engine's AOT publish and KOS Shell need Visual Studio 2022 Build Tools (C++ workload).

## The tweak catalog is generated

`data/tweaks/*.json` → `data\Generate-Catalog.ps1` → `toolbox/src/KosToolbox.Core/Catalog/Generated/*.g.cs`. The generated files are
committed and never edited by hand; the build of KosToolbox.Core fails when one is stale. `CatalogGoldenTests` (a golden list of
every entry and the settings it writes) and `CatalogDelegateTests` show what a change did. A catalog entry's texts, in English and
Brazilian Portuguese, live in its JSON. Details: [data/README.md](../data/README.md).

## Conventions

- **Language.** Code, comments, docs and commit messages in English. Text the user sees lives in `Txt`
  (`KosToolbox.Core/Text/Txt.*.cs`, English and Brazilian Portuguese); a catalog entry's text lives in its JSON.
- **MVVM** with the project's own `ObservableObject`, `RelayCommand` and `AsyncCommand` (KosToolbox.Wpf). Pages derive from `PageViewModel`; the
  sidebar pages are listed in `MainViewModel.NavGroups`. XAML templates are in `Views/*Templates.xaml`, the theme in
  `Themes/Theme.xaml` (monochrome). Animations go through `Motion` (KosToolbox.Wpf) and follow `AppSettings.EnableAnimations` only.
- **Read the system before and after a change**, and report only what was read back. Nothing applies by itself, except at the
  Toolbox's startup the GPU color settings and the GPU overclock profile.
- **No "are you sure?" dialogs.** A button applies and the result goes to a toast. The exception: High-risk catalog entries
  (`Tweak.Risk = High`) confirm once first.
- **Elevation.** Changes made as a standard user go through `ElevatedJob` (`--elevated-job`), which validates every value again.
  Elevated runs of a program from the KOS `tools` folder need `ToolDiscovery.OwnerProblem(path)` to be null. Administrator data
  under `%ProgramData%\TheKOS` is created with `GpuTuner.PrepareDirectory`. Debloat deletions go through `DebloatFiles`.
- **Gamemode** changes to other processes and peripherals are journaled (`GamemodeSystemState`) and undone only where they are
  still as gamemode left them.
- **Errors.** A C# `catch` that does nothing says why beside it; CI's `check-empty-catch.ps1` enforces it.
- **No telemetry.** Every network call is listed in [network.md](network.md); update checks are opt-in and an update installs only on a click.

## The image's files

- Every `.cmd`/`.bat` file must keep CRLF line endings (LF breaks `call` and `goto`); `.gitattributes` enforces it on checkout.
- `image/` is imported byte for byte (`/image/** -text`): BOMs, UTF-16 `.reg` files and LF-only scripts stay as they are.
- Scripts whose SHA-256 is pinned in `KosCatalog` change their hash when edited: update the pin (and `installer\Update-PinnedScripts.ps1`) in the same change.
- Third-party binaries never enter Git: they are listed in `manifests/dependencies.json` and [THIRD-PARTY.md](../THIRD-PARTY.md),
  `scripts\restore-dependencies.ps1` puts them back, and `scripts\check-repo.ps1` (also in CI) guards it.
- Windows PowerShell 5.1 reads UTF-8 without a BOM as ANSI: keep the BOMs that exist.
