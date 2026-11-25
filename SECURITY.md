# Security policy

## Reporting a vulnerability

Please do not open a public issue for a security problem. Use GitHub's private vulnerability reporting for this repository
(Security tab, "Report a vulnerability"). Include what you found, how to reproduce it and which version you tested.

## What matters most here

KOS runs elevated and changes system state, so these areas get the closest review:

- the elevated job channel (`--elevated-job`), which must revalidate every value it receives;
- the signed release manifest and the downloader (the public key is `installer/kos-release.ispublickey`);
- the dependency manifest (`manifests/dependencies.json`): every third-party download is pinned by SHA-256;
- scripts that run as administrator (their SHA-256 is pinned in the toolbox catalog);
- anything that touches Defender, SmartScreen, the firewall driver, boot settings or partitions.

## Supported versions

Only the latest release is supported.

## Known trade-offs

KOS is a gaming-oriented Windows build and some profiles turn protections off on purpose (see
[docs/security-profiles.md](docs/security-profiles.md)). Those are documented design decisions, not vulnerabilities.
