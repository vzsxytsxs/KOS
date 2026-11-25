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
- UI: view models with fakes (L1) + the app opened in the VM with a screenshot (L3).

## Rules

1. A test that cannot fail does not count: break the code on purpose once, see the test fail, restore it.
2. Record the full-suite baseline (tests and passes) at the start of a piece of work; at the end the totals are equal or higher.
   Never disable, skip, delete or loosen a test to get green.
3. Release-build every solution you touched; `shell\build.cmd` if C++ changed; publish what changed.
4. CI (GitHub Actions, `windows-latest`) must be green before a phase closes.
5. **Host safety:** never apply tweaks, services, `bcdedit`, firewall, driver, policy or partition changes on the PC you develop on.
   Only inside a VM, on a VHDX or in a temporary hive. Check free disk space before generating an ISO.
6. VMs: the test VM is `KOS-test`; new ones are named `kos-test-*`. Other VMs are never touched. The job-channel agent exists only
   in test VMs, never in a release image.
7. Reports are honest: failures, skipped tests and half-done work are listed, not hidden.

## Repository checks

`scripts/check-repo.ps1` (also run by CI) fails when a third-party binary is tracked, when the dependency manifest is malformed or
not covered by `image/.gitignore`, or when `THIRD-PARTY.md` misses a manifest entry. The xUnit tests in
`toolbox/tests/KosToolbox.Core.Tests/ImageImportTests.cs` check the imported image byte for byte (pinned script hashes, CRLF in
`.cmd`/`.bat`, UTF-8 BOMs, the `kos-expected.json` copy).
