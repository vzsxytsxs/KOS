# How KOS is tested

KOS changes Windows deeply, so a change is "done" only with evidence: the exact commands that were run and the relevant output.
What could not be tested is reported as **not verified**, with the reason. "It should work" is not a result.

## Test levels

| Level | What | Where |
|---|---|---|
| **L1** unit | `dotnet test` on the `*.Core.Tests` projects with synthetic data | any machine, CI |
| **L2** isolated system | a temporary registry hive (`reg load`), VHDX virtual disks, temporary folders | the developer's PC, never real disks or the real registry |
| **L3** VM | VMware Workstation VM, a known snapshot, commands through the job channel in [`scripts/vm`](../scripts/vm/README.md) | developer only (end users do not need a VM) |
| **L4** real hardware | only devices the maintainer owns; run by a person from a short checklist | manual |

Minimum level by kind of change:

- tweak, catalog or registry: L1 + L3 (apply in the VM, read the real value back, restore, read again);
- image script, `RunOnce.cmd`, build, ISO: L3 in a **new** VM created from the generated ISO, plus `image/tests/verify-iso.ps1`;
- partitioning or DISM apply: L2 on a VHDX + L3 with a second virtual disk;
- peripherals: L1 with recorded or synthetic packets; real hardware only through L4;
- UI: view models with fakes (L1) + the app opened in the VM with a screenshot (L3), or `/ui-shot` for the page layout.

## Rules

1. **No claim without evidence.** A change report shows the commands that were run, the relevant output and the pass/fail counts. Anything
   that could not be run is listed as *not verified* with the reason.
2. **A test that cannot fail does not count.** For each important new test, break the code on purpose, see the test fail, restore the code,
   and say so in the report.
3. **No regressions.** Record the full-suite baseline (tests, passed, failed, skipped) before you start; at the end the totals are equal or
   higher. Never disable, skip, delete or loosen a test to get green. If an old test is wrong (for example it assumes your PC's defaults),
   explain why and get the maintainer's approval before changing it.
4. **Build everything you touched** in Release (toolbox and governor solutions), `shell\build.cmd` if C++ changed, and publish what
   changed (the Native AOT engine too when it was touched). Zero errors; a new warning needs a reason.
5. **CI must be green** (GitHub Actions, `windows-latest`) before a phase closes. Never change the workflow to hide a failure.
6. **Host safety.** Never apply tweaks, services, `bcdedit`, firewall, driver, policy or partition changes on the PC you develop on. Only
   inside a VM, on a virtual disk or in a temporary hive. On the host you only read. Check free disk space before generating an ISO.
7. **VMs.** The test VM is `KOS-test`; new ones are named `kos-test-*`. Other VMs are never touched. The job-channel agent exists only in
   test VMs, never in a release image. A new ISO is validated in a new VM.
8. **Secrets and releases.** Development uses a test signing key; the release key is only used by `installer\build-release.ps1`, only when
   the maintainer says "release". The script has no default key: `-SigningKey <key file>` is required, and without it the script stops
   before reading or writing anything (`ReleaseScriptTests` runs only those checks, never the script).
9. **Honest reports.** Failures, skipped tests and half-done work are listed, not hidden.

An independent review (a second reader that sees the git range and the commands, not the author's conclusion) closes every work item;
changes to the updater, the manifest, drivers, firewall, ACLs, release scripts or elevated jobs also get a security review.

## The tweak harness (every catalog tweak, in a VM)

`TweakHarness` (`KosToolbox.Core/Tweaks`) takes each catalog tweak through the real engine: read, apply **every option**, read back, restore the original state, read again. It
changes the system, so it exists only in a **test build** (`-p:KosTestUpdate=true`, the define `KOS_TESTUPDATE`; `installer\build-release.ps1` refuses a published `KosToolbox.exe` that
contains the switch) and refuses to run unless the BIOS says VMware, `C:\kosagent` (the job agent) exists and the process is elevated (`HarnessGuard`). It never runs on a real PC.

```powershell
KosToolbox.exe --tweak-harness <folder> [only=id,id] [skip=id,id] [from=N] [count=N]   # no console: it writes files
```

It appends one JSON line per tweak to `results.jsonl` (status, per-option results, the restore text), keeps `progress.txt` for the tweak in progress and writes `summary.txt` at the end.
Statuses: **Pass**; **Inexact** (every option applied and read back, and the restore went back to the same option; the only differences are a value that the catalog treats as the same as absent, now written explicitly, or an optional setting that was unavailable before and reads a value after (an option installed what it needs, such as Open-Shell, and the restore doesn't uninstall it; for an optional service this can also be a service key the restore left behind, so read the listed differences): a value that became another value is a Fail);
**Fail** (an option did not read back, or the restore refused or left settings changed); **Refused** (the engine refused every option); **Unavailable** (a component is missing, with the
reason); **Skipped** (what would cut the VM channel, such as the KOS firewall); **Error**. A tweak that does not finish in 15 minutes ends the run with exit code 4 and is started again with
`from=<index + 1>`: the first servicing (DISM) change after a snapshot revert takes about 14 minutes in the test VM. The harness itself is tested with fakes (`TweakHarnessTests`, with
mutation runs), and `CatalogStaticTests` check every tweak without a VM (an applied option reads back as itself, registry values are writable as their kind, options differ).
The findings of a run are a bug list in the maintainer's backlog, not test failures: they are not hidden and not turned into a red CI.

## Run it yourself

The SDK is in `%LOCALAPPDATA%\Microsoft\dotnet\dotnet.exe` (the `dotnet` in Program Files is runtime only).

```powershell
$dotnet = "$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe"
& $dotnet test toolbox\tests\KosToolbox.Core.Tests -c Release --nologo -v q
& $dotnet test governor\tests\KosGovernor.Core.Tests -c Release --nologo -v q
& $dotnet test governor\tests\KosGovernor.App.Tests -c Release --nologo -v q   # the Governor's WPF app: navigation, drawers, views from their source
& $dotnet build toolbox\src\KosToolbox -c Release -v q --nologo     # the tests don't compile the WPF app
python -I -B scripts\vm\test_server.py                              # rules of the VM job channel server
powershell -File scripts\check-repo.ps1                             # repository hygiene (see below)
powershell -File scripts\check-links.ps1                            # broken links in README and docs
powershell -File scripts\check-empty-catch.ps1                      # every empty C# catch has its reason beside it
```

## What CI checks

Every pull request (its merge with the base branch; a pull request with a merge conflict gets no run, and no checks is not green) and every push to `main` runs one step per command on `windows-latest` (a red step is never
hidden by a green one):

| Step | Fails when |
|---|---|
| Repository checks (`scripts/check-repo.ps1`) | a third-party binary, key or token file is tracked; the dependency manifest is malformed or not covered by `image/.gitignore`; `THIRD-PARTY.md` misses an entry; a first-party binary changed; a tracked `.lnk` carries data about the PC it was made on (machine name, cached paths, volume serial or label, network share) or is malformed |
| Links (`scripts/check-links.ps1`) | a relative link or `#anchor` in a Markdown file (outside `image/`) points to nothing |
| Empty catch blocks (`scripts/check-empty-catch.ps1`) | a C# `catch` has no statement and no comment (an empty catch needs its reason beside it). It scans `.cs` files only: the two `catch (...)` blocks of `shell/KosShell.cpp` carry their reason by hand |
| VM channel server rules | `scripts/vm/test_server.py` fails |
| Builds (toolbox, governor, `vmallow`) | the Release build has an error, or NuGet reports a known high-severity package (`NU1903`) |
| Engine Native AOT compile check | the engine does not compile with the AOT compiler |
| KOS Shell (C++) | `shell\build.cmd` fails |
| Tests (toolbox, governor) | any test fails; the assertion message is printed |
| Coverage | no coverage **target**: it publishes the measured line and branch coverage in the job summary and as an artifact. (It runs even after a failure, and turns red only when no coverage report exists because the tests did not run.) |

The release build (`.github/workflows/release.yml`) is separate: started by hand, it runs the tests, publishes the apps with the release's
version, checks them (`scripts/check-release-build.ps1`) and uploads them unsigned (KOS is not code signed: [code-signing.md](code-signing.md)). A pull request that
changes it or `scripts/check-release-build.ps1` runs its build job, so it is tested before it is merged.

`ImageImportTests` (in the toolbox tests) read the checkout itself: pinned script hashes, CRLF in every `.cmd`/`.bat` of the image,
UTF-8 and UTF-16 BOMs, and the `kos-expected.json` copy. Third-party files are not in a clone, so these checks only use files Git delivers.
