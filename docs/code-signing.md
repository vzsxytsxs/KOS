# Code signing policy

**Status: the KOS programs are not code signed yet.** Windows shows the programs and the installer as coming from an unknown publisher. This page says how signing is meant to work and who decides; it will name the certificate once there is one.

## What gets signed, and how

- Only programs built from this repository's source: KOS Toolbox, KOS Firewall, KOS Equalizer, KOS Governor and KOS Engine (and, once they carry version information, KOS Shell and the Equalizer's audio effect). Third-party programs that KOS installs or uses are never signed with the KOS certificate.
- The release build runs on GitHub Actions from a commit of this repository ([`.github/workflows/release.yml`](../.github/workflows/release.yml)), started by hand. It runs the tests, publishes the apps with the release's version and product name, checks them (`scripts\check-release-build.ps1`) and hands them to signing. Nothing built on a developer's PC is signed.
- Every signing request is approved by hand by an approver (below). The workflow never creates a GitHub release.
- What the online installer downloads is pinned separately: `kos-release.ini` lists the SHA-256 of every part and is signed with the KOS release key, which the installer and the Toolbox check before anything is installed ([installer](../installer/)).

## Team roles

The project has one maintainer, [vzsxytsxs](https://github.com/vzsxytsxs), who holds every role:

- Committers and reviewers: [vzsxytsxs](https://github.com/vzsxytsxs). Pull requests from anyone else are reviewed by the maintainer before they are merged.
- Approvers: [vzsxytsxs](https://github.com/vzsxytsxs).

Everyone with a role uses multi-factor authentication on GitHub and on the signing service.

## Privacy policy

This program will not transfer any information to other networked systems unless specifically requested by the user or the person installing or operating it. KOS has no telemetry; every host the programs can contact, and when, is listed in [network.md](network.md) (the update check is opt-in).

## What the programs change

The KOS programs change Windows settings, and some of those changes lower security (for example turning off memory integrity or a mitigation). Nothing is changed without a click, and the options that lower security say what they expose and ask for confirmation first ([security-profiles.md](security-profiles.md)). The programs are removed through Windows' Installed apps (the online installer registers its uninstaller as "KOS").
