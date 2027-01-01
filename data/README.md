# data/

The one place KOS data is written. The code and scripts that use it are **generated** from these files, so a change is made here once.

| Path | What |
|---|---|
| `tweaks/<category>.json` | tweak catalog entries of one category (Phase 3 item 1; **Services** is the first migrated) |
| `schema/tweaks.schema.json` | the schema of those files (checked by `DataCatalogTests` with a small validator) |
| `power-plans.json` | the four KOS power plans: the Windows plan each one starts from and every value written over it, with its reason and source (embedded in the Toolbox; `KosPowerPlans.cs` reads it and chooses the plan by the processor, `KosPowerPlansTests`) |
| `image/components.json`, `image/registry.json`, `image/autounattend.xml` | what the build removes from and writes into a Microsoft image (`image\building\steps\install\02-image-components.ps1`, `steps\boot\05-setup-checks.ps1`), and the answer file it puts on the ISO; every item of the old NTLite preset is reproduced or named with a reason (`ImageComponentsParityTests`, `docs/image-components.md`). `kos-expected.json` reads them through `Generate-KosExpected.ps1`. |
| `Generate-Catalog.ps1` | `tweaks/*.json` → `toolbox/src/KosToolbox.Core/Catalog/Generated/KosCatalog.<Category>.g.cs` |

## Change an entry

1. Edit the JSON.
2. `powershell -NoProfile -File data\Generate-Catalog.ps1` writes the generated files (commit them with the JSON).
3. `powershell -NoProfile -File data\Generate-Catalog.ps1 -Check` exits 1 when a generated file is out of date, missing or has no JSON.
4. When a script's pin (`"sha256"`) changed: `powershell -NoProfile -File installer\Update-PinnedScripts.ps1` too, so KOS Setup replaces the older version on installed PCs (the old pin stays listed as an older KOS version; [docs/toolbox.md](../docs/toolbox.md), *The pinned scripts*).

The build of `KosToolbox.Core` runs the check and **fails** with the command above if a generated file is stale: it never writes. CI builds, so a commit with a stale generated file is red.

## Why a migrated entry is the same entry

`toolbox/tests/KosToolbox.Core.Tests/Golden/catalog-tweaks.txt` is every tweak of the catalog (all properties and every setting they write) as taken from the C# catalog **before** the first migration. `CatalogGoldenTests` compares the live catalog with it, so moving an entry from C# to `data/` must leave the file unchanged. A deliberate change to the catalog changes it on purpose, in the same commit (`KOS_WRITE_GOLDEN=1 dotnet test ... --filter CatalogGoldenTests` rewrites it).

## Migration state

| Part | State |
|---|---|
| every tweak of the main list (Windows and Power pages, 129 entries incl. the High-risk ones) | in `tweaks/*.json`, one file per category: `plain-*` (no script, delegate or High risk, by tab), `with-scripts`, `with-delegates`, `high-risk`, `high-risk-critical` (Windows Update, Defender, Firewall) |
| Services page (9 start-type choices) | `tweaks/services.json` |
| `tweaks/order.json` | the order the UI shows the main list in |
| the NVIDIA and AMD Radeon entries | stay C# (`KosCatalog.Nvidia.cs`, `KosCatalog.Amd.cs`): they are built from the GPUs found on the PC |
| the 22 actions (buttons) | stay C# (`KosCatalog.cs`, Nvidia, Amd): each is a function |
| the code behind Compatibility / Refuse / Prepare / SecurityDetail | `KosCatalog.Delegates.cs` (and a few methods of other classes): an entry names one, the generator only accepts the names it lists |
| `kos-expected.json`, parts of `RunOnce.cmd` | still produced as before (`image\building\Generate-KosExpected.ps1`) |

## What the generator refuses

It is the first line of defence for data that becomes code: notes are written as comments with every non-ASCII character escaped; script paths are relative with no `..`; script `args` and `stdin` use a short alphabet; delegate names and setting classes come from lists; an entry that uses a protection-weakening setting (Utilman, CFG, process mitigations, KOS Firewall, the RW driver, memory integrity, driver blocklist, Defender or firewall policy keys, DEP / test signing) must be High risk with a note and a risky option. `DataGeneratorSecurityTests` runs hostile data through the real generator.

## Portuguese

Every tweak and service entry carries a `"pt"` object with the Brazilian Portuguese of its texts: `name`, `description` and, when the entry has them, `friendly`, `securityNote`, `confirmationNote`, `risk` (the risk note), `evidence` (the evidence note) and `options` (`{ "<option key>": "<label>" }`, one per option). The generator writes each text as `UiLanguage.Pick("<English>", "<Portuguese>")`, so the app shows the one chosen in Settings › Language. It **refuses** an entry whose `pt` is missing, isn't an object, lacks a text the entry has, has an empty or non-string text, names a key or option the entry doesn't have (a misspelt key would be lost silently), or gives a Portuguese for an `@Txt.` text (that one has its Portuguese in `Txt`). Keys, ids, option keys, tabs and groups stay English (tabs and groups are shown through `Txt.CatalogHeading`). Windows names in the Portuguese follow Windows pt-BR. `CatalogLanguageTests` checks every entry reads differently in Portuguese (with a short list of texts that are the same on purpose), and `DataGeneratorSecurityTests` runs hostile Portuguese through the generator.

A tweak entry may carry `"evidence": { "level": "proven" | "marginal" | "placebo", "note": "what was measured, on what" }`, absent = not measured. The Toolbox's Latency › A/B tab produces the line (Copy evidence) from a measure → apply → measure run; paste it into the entry and run `Generate-Catalog.ps1`. `"measurable": true` marks an entry that can change performance or latency (CPU scheduling, timers, interrupts/DPC, GPU presentation, power states): only those are offered by the A/B tab (`AbPendingTests` holds the reviewed list; the GPU entries set it in C#).
