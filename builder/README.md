# KOS Builder

A WPF app (a sibling of KOS Firewall: the toolbox's `AppWindow`, theme and helpers) that builds the KOS ISO. It runs the image engine in `image/building` (`build.ps1`, `preflight.ps1`) and shows what it reports; it never does the engine's work itself. Always administrator (DISM).

- `src/KosBuilder.Core`: finds the engine (`image\building` of the checkout whose nearest `builder` folder holds the app, and only when the app's own folder is one its user can change: a developer's checkout. An app only administrators can change, such as an installed copy, never uses an engine: a build also reads `image\src`, `data\image`, `installer` and the publish folders, and anything there a user could change would run or land in the image as administrator. Nothing else above or beside the app is looked at), runs its scripts through Windows PowerShell 5.1 (`PowerShellRunner`) and reads the files they write (`PreflightReport`); the version gate (`WindowsBuilds`, from `data/validated-windows-builds.json`, embedded).
- `src/KosBuilder`: the page (`BuilderPageViewModel`, `BuilderTemplates.xaml`). The window's side bar has the build and the toolbox's **Partitions** page (`PartitionsPageViewModel` and `PartitionsTemplates.xaml`: the same table, map, actions, pending changes, Windows install to a partition and USB stick; see [docs/toolbox.md](../docs/toolbox.md)); it reads the disks when its entry opens.
- `tests/KosBuilder.Core.Tests`: L1 with a fake engine, L2 with the real engine scripts. They find the engine as the app does, so their build output must stay under the checkout's `builder` folder (no `--artifacts-path` outside it). `tests/KosBuilder.App.Tests`: the page's view model with a fake engine.

Today: a base folder from Windows media, made in a folder that must not exist yet (created admin-only): from a Windows ISO file you have (`prepare-base.ps1`, SHA-256 shown to compare with the download page) or downloaded from Microsoft's own catalog (26H2 latest or 25H2, en-US or pt-BR; `WindowsMedia`, `esd-to-base.ps1`; every request in [docs/network.md](../docs/network.md)), the preflight with its gates (Pro only; en-US or pt-BR and a verified build, or the build number typed in the page), and a build with its options (security profile, anticheat, Defender removed or kept off, Utilman) and extras (the engine's steps\extras and ESD), its log split by stage (`kos-build-logs\<date-time>` next to the ISO: `build.log` plus one file per stage) and Resume for a build that stopped. The gates are the builder's: `build.cmd` run by hand builds what it is given. Coming in Phase 4: VM verification, the image without the third-party image editor. Specific builds through UUP dump are deferred.

Installed like the other KOS apps: published to `builder\publish\win-x64` (the `/publish` skill), KOS Setup's **KOS Builder** part (not ticked by default) puts it in `Program Files\KOS\builder`, the image carries it too, and the Toolbox's Tools › Programs opens it (the first card) (KOS Engine's tray doesn't). An installed copy has no engine beside it yet: it says so and builds only from a KOS checkout (run the `KosBuilder.exe` published in its `builder` folder).

The L2 tests run the real engine scripts on temp folders; `BaseIsoTests` also attach small ISOs they write with IMAPI2 (read-only, detached again). See [docs/building.md](../docs/building.md).

```powershell
$dotnet = "$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe"
& $dotnet build builder\KosBuilder.sln -v q --nologo
& $dotnet test builder\tests\KosBuilder.Core.Tests -v q --nologo
& $dotnet test builder\tests\KosBuilder.App.Tests -v q --nologo
```
