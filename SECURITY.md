# Security

Meerkat holds access tokens and reaches other machines over SSH, so reports about its security are
taken seriously and are welcome.

## Reporting a vulnerability

Please do not open a public issue. Report it in private instead:
[Report a vulnerability](https://github.com/dominique-boerner/meerkat/security/advisories/new).
Only the maintainer sees the report.

It helps to say which version you use, what you did and what happened. Meerkat is maintained by one
person in their spare time; expect a first answer within a week.

## Supported versions

Fixes go into the latest release. Meerkat updates itself, so there are no older versions that are
maintained alongside it.

## What a release comes with

- `SHA256SUMS.txt` with the checksum of every file of the release.
- `SHA256SUMS.txt.sig`, a [signature of that file](docs/signing-updates.md) which the updater
  verifies with the public key built into the installed version.
- From release 1.12.0 on: a statement signed by GitHub that each download was built by the
  release workflow of this repository from the tagged commit, and a list of the packages the
  application is made of (`Meerkat-<version>-sbom.cdx.json`).

How to check a download is described in the
documentation, under [Verifying a download](docs/install/verifying-a-download.md). The downloads for Windows are not signed with a code
signing certificate yet, which is why Windows asks before it runs the setup. The disk images for
macOS are [signed and notarized](docs/signing-for-macos.md).
