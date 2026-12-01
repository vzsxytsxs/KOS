# KOS Builder

A WPF app (a sibling of KOS Firewall and KOS Equalizer: the toolbox's `AppWindow`, theme and helpers) that builds the KOS ISO. It runs the image engine in `image/building` (`build.ps1`, `preflight.ps1`) and shows what it reports; it never does the engine's work itself. Always administrator (DISM).

- `src/KosBuilder.Core`: finds the engine (an `engine` folder next to the app, or `image\building` of a checkout), runs its scripts through Windows PowerShell 5.1 (`PowerShellRunner`) and reads the files they write (`PreflightReport`); the version gate (`WindowsBuilds`, from `data/validated-windows-builds.json`, embedded).
- `src/KosBuilder`: the page (`BuilderPageViewModel`, `BuilderTemplates.xaml`).
- `tests/KosBuilder.Core.Tests`: L1 with a fake engine, L2 with the real `preflight.ps1` on folders in a temp folder (it only reads). `tests/KosBuilder.App.Tests`: the page's view model with a fake engine.

Today: the preflight, and a test build (no extras) with its log split by stage (`kos-build-logs\<date-time>` next to the ISO: `build.log` plus one file per stage) and Resume for a build that stopped. Coming in Phase 4: ISO selection, build options, VM verification, the image without the third-party image editor. See [docs/building.md](../docs/building.md).

```powershell
$dotnet = "$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe"
& $dotnet build builder\KosBuilder.sln -v q --nologo
& $dotnet test builder\tests\KosBuilder.Core.Tests -v q --nologo
& $dotnet test builder\tests\KosBuilder.App.Tests -v q --nologo
```
