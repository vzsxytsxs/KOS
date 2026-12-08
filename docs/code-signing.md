# Code signing

**The KOS programs are not code signed.** KOS is a hobby project, and its maintainer decided not to buy or apply for a code signing certificate. Windows shows the programs and the installer as coming from an unknown publisher, and SmartScreen may warn when the installer is first downloaded.

## Where integrity comes from instead

- **The signed release manifest.** Every release has a `kos-release.ini` that lists the SHA-256 of each part the online installer downloads. The manifest is signed with the KOS release key; the installer and the Toolbox's update check verify it against the public key they carry (`installer/kos-release.ispublickey`) and refuse a part whose hash differs, before anything is installed ([installer](../installer/)). The signed manifest also carries an expiry date (`expires=`, one year after the build by default, `build-release.ps1 -ValidDays`): after that day both refuse it, so an old manifest replayed by a mirror or a network can't hide newer releases forever. From the release that brought this check on, KOS Setup never installs a release older than the one the PC has (an older KOS-Setup.exe doesn't check) (no rollback to a release with known problems; the same release again is a repair), and the Toolbox never offers one.
- **Not done: an SBOM or a build attestation.** An SBOM (the list of every component and version in a release) would only restate what `manifests/dependencies.json` and the project files already pin, and an attestation (a signed statement that a given CI run built the files) only means something when CI builds the shipped files, which it doesn't here (see the next point): attesting a release built on the maintainer's PC would vouch for that PC, which the release key's signature already does. Both are worth adding if releases move to a CI build.
- **What goes into a release.** The files you download are built on the maintainer's PC: `installer\build-release.ps1` zips the locally published apps and refuses third-party files that don't match `manifests/dependencies.json`. The release build on GitHub Actions ([`.github/workflows/release.yml`](../.github/workflows/release.yml), started by hand) only checks that this repository's source builds, passes its tests and carries the release's version and product name (`scripts\check-release-build.ps1`); its files are not shipped. So what protects you is the signed `kos-release.ini` and the SHA-256 checks above, not the build machine.
- Third-party programs that KOS installs or uses keep their own publishers' signatures, if any.

## Team roles

The project has one maintainer, [vzsxytsxs](https://github.com/vzsxytsxs), who holds every role: committer, reviewer and the only person who uses the release key. Pull requests from anyone else are reviewed by the maintainer before they are merged.

## Privacy policy

This program will not transfer any information to other networked systems unless specifically requested by the user or the person installing or operating it. KOS has no telemetry; every host the programs can contact, and when, is listed in [network.md](network.md) (the update check is opt-in).

## What the programs change

The KOS programs change Windows settings, and some of those changes lower security (for example turning off memory integrity or a mitigation). Nothing is changed without a click, and the options that lower security say what they expose and ask for confirmation first ([security-profiles.md](security-profiles.md)). The programs are removed through Windows' Installed apps (the online installer registers its uninstaller as "KOS").
