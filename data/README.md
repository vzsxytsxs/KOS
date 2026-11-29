# data/

The one place KOS data is written. The code and scripts that use it are **generated** from these files, so a change is made here once.

| Path | What |
|---|---|
| `tweaks/<category>.json` | tweak catalog entries of one category (Phase 3 item 1; **Services** is the first migrated) |
| `schema/tweaks.schema.json` | the schema of those files (checked by `DataCatalogTests` with a small validator) |
| `Generate-Catalog.ps1` | `tweaks/*.json` → `toolbox/src/KosToolbox.Core/Catalog/Generated/KosCatalog.<Category>.g.cs` |

## Change an entry

1. Edit the JSON.
2. `powershell -NoProfile -File data\Generate-Catalog.ps1` writes the generated files (commit them with the JSON).
3. `powershell -NoProfile -File data\Generate-Catalog.ps1 -Check` exits 1 when a generated file is out of date, missing or has no JSON.

The build of `KosToolbox.Core` runs the check and **fails** with the command above if a generated file is stale: it never writes. CI builds, so a commit with a stale generated file is red.

## Why a migrated entry is the same entry

`toolbox/tests/KosToolbox.Core.Tests/Golden/catalog-tweaks.txt` is every tweak of the catalog (all properties and every setting they write) as taken from the C# catalog **before** the first migration. `CatalogGoldenTests` compares the live catalog with it, so moving an entry from C# to `data/` must leave the file unchanged. A deliberate change to the catalog changes it on purpose, in the same commit (`KOS_WRITE_GOLDEN=1 dotnet test ... --filter CatalogGoldenTests` rewrites it).

## Migration state

| Category | State |
|---|---|
| Services (7 service/driver start choices) | in `tweaks/services.json` |
| everything else in `KosCatalog.cs`, `KosCatalog.Nvidia.cs`, `KosCatalog.Amd.cs` | still C# (waits for the user's go-ahead after checkpoint 2) |
| `kos-expected.json`, parts of `RunOnce.cmd` | still produced as before (`image\building\Generate-KosExpected.ps1`) |
