# Contributing

Thanks for helping. KOS changes Windows deeply, so changes are small, tested and explained. How the repository is laid out,
which project uses which and the conventions the code follows: [docs/architecture.md](docs/architecture.md).

1. Fork the repository and open a branch with a descriptive name.
2. Keep each change focused: one logical change per commit.
3. Say which registry keys, services, files or tasks it touches, and include a way to revert it.
4. Write code, comments, commit messages and documentation in **English**. A commit message is a subject of about 72 characters
   at most, a blank line, then the detail in the body (what changed, why, how it was tested).
5. Test it. New non-trivial logic (parsers, decoders) needs an xUnit test in the matching `*.Core.Tests` project; the test must be
   able to fail (break the code on purpose once and check). Run `dotnet test` for `toolbox/tests` and `governor/tests` before
   you open the pull request. How we test, and the levels (L1 unit, L2 isolated system, L3 VM, L4 real hardware): [docs/testing.md](docs/testing.md).
6. **Never apply tweaks, services, boot settings, firewall, driver or partition changes on your own PC while testing.**
   Use a VM, a virtual disk or a temporary registry hive.
7. **No third-party binaries in Git** (`.exe .dll .sys .cab .msi .zip` and similar). Add them to `manifests/dependencies.json`
   with the official URL, version, SHA-256, license and expected signature, and to `THIRD-PARTY.md`. A pull request that adds
   an executable without stating its origin, version, license and hash will not be merged.
8. A C# `catch` that does nothing needs its reason beside it (`catch (IOException) { } // already deleted`); otherwise handle the error or
   log it with `Log`. CI runs `scripts/check-empty-catch.ps1` and fails on an empty catch without one.
9. Scripts in `image/` are imported byte for byte: `.cmd` and `.bat` files must keep CRLF line endings, and scripts whose
   SHA-256 is pinned in `KosCatalog` change their hash when edited (update the pin in the same pull request).
10. Open the pull request with the goal, the risks, the results and the evidence (commands and output).

No telemetry: any new network call must be documented in the pull request and in the docs.
