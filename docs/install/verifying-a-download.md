# Verifying a download

A download does not have to be taken on trust: every release says what its files are, where they were built and what they are made of.

The downloads for Windows are not signed with a code signing certificate yet. Windows therefore asks
before it runs the setup, under *Windows protected your PC*; *More info* leads to *Run anyway*. The
disk images for macOS are signed and notarized, see [On macOS](macos.md). On no system do you have
to take a file on trust, though:

- **It is the file that was published.** Every release has a `SHA256SUMS.txt`. Compare it with
  `(Get-FileHash Meerkat-<version>-win-x64-setup.exe).Hash`. On Linux,
  `sha256sum Meerkat-<version>-linux-x64.tar.gz` prints the figure to compare, on macOS
  `shasum -a 256 Meerkat-<version>-osx-arm64.dmg`.
- **It was built from this source.** From release 1.12.0 on, GitHub states with its signature
  that a download was built by the release workflow of this repository from the tagged commit. The
  [GitHub CLI](https://cli.github.com) checks a file against that statement:

  ```powershell
  gh attestation verify Meerkat-<version>-win-x64-setup.exe --repo dominique-boerner/meerkat
  ```

- **What it is made of.** `Meerkat-<version>-sbom.cdx.json` lists the packages Meerkat is built
  from, in the CycloneDX format. The .NET runtime that the setup and the self-contained archive
  bundle is not part of the list.

How to report a vulnerability is described in [SECURITY.md](../../SECURITY.md).
