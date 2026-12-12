# Releases

Releases are built by GitHub Actions from a tag. This is what a release consists of, and what has to be done by hand.

Releases are built by GitHub Actions. Pushing a tag of the form `v<major>.<minor>.<patch>` runs the
tests, publishes the setup and both archives for Windows, both archives for Linux, both disk images
for macOS, the packages for plugins and a list of what Meerkat is made of with SHA-256 checksums,
attests where the downloads come from and creates the GitHub release:

```powershell
git tag v1.0.0
git push origin v1.0.0
```

The setup is built from [build/installer/Meerkat.iss](../../build/installer/Meerkat.iss) with
[Inno Setup](https://jrsoftware.org/isinfo.php) 6.3 or later. `./build/Publish-Release.ps1` needs it
on your computer as well, unless you pass `-SkipInstaller`.

The disk images for macOS are signed and notarized by the release; [Signing for macOS](../signing-for-macos.md)
tells what that needs. [Signing updates](../signing-updates.md) does the same for the signature of
the checksums, which the updater verifies.

If the repository has a secret named `WINGET_TOKEN`, a release without a version suffix also opens
the pull request that brings it to winget as `DominiqueBoerner.Meerkat`. The token is a classic
GitHub token with the scope `public_repo`. The package has to exist in
[microsoft/winget-pkgs](https://github.com/microsoft/winget-pkgs) first, which takes one submission
by hand: `wingetcreate new <address of the setup>`.

Before tagging, move the entries under `Unreleased` in [CHANGELOG.md](../../CHANGELOG.md) to a section for
the new version. That section becomes the release text and is what the in-app updater shows.

The packages `DominiqueBoerner.Meerkat.Abstractions` and `DominiqueBoerner.Meerkat.Ssh` carry the
`ContractVersion` from `Directory.Build.props` instead of the version of the release. Raise its
minor number when the contracts gained something and its major number when something a plugin may
use was removed or changed; Meerkat then refuses plugins built against the old major version.

`./build/Test-Contracts.ps1` checks this, and runs for every pull request and before a release. It
compares the public types and members of both projects with the packages on nuget.org: a version
that is published has to be exactly what was published, a new minor version may add, and only a new
major version may remove or change. It fails when `ContractVersion` has to be raised, and says what
differs. It compares signatures only: a member that behaves differently than before, or a resource
of the theme that was renamed, is not found.

A release without a version suffix also publishes the two packages on nuget.org. Should that part
fail, start the workflow *Release* by hand with the tag of the release; it then only brings the
packages of that release there. No secret is
needed for that: a trusted publishing policy of the nuget.org account names this repository and
`release.yml`. A version that is there already is left as it is, and cannot be replaced; a change of
the contracts only reaches those who build plugins when `ContractVersion` was raised with it.

The template for plugins, `DominiqueBoerner.Meerkat.Templates`, goes the same way, but carries the
version of the release, so every release publishes it anew. It lies in `templates/Meerkat.Templates`;
the project it creates references the contracts in the version of `ContractVersion`, and packing it
fails when the two differ. `./build/Test-Template.ps1` creates a plugin from it and builds it, and
runs for every pull request.

A release without a version suffix also starts the workflow of the website, which builds the
pages, the documentation and the storybook from the new tag; see
[Where the website gets its parts from](building.md#where-the-website-gets-its-parts-from).

## What the scanners say

After the release is published, the job *Scan the downloads* sends what a user runs, the setup and
the archives for Windows, the archives for Linux and the disk images for macOS, to
[VirusTotal](https://www.virustotal.com). For each it writes how many scanners flag the file, with
a link to the page of VirusTotal about it, into the summary of the run and as a section
*VirusTotal* to the end of the text of the release. It takes some ten minutes, as the free API
answers four requests a minute.

The job needs the secret `VIRUSTOTAL_API_KEY` of the repository: the API key of a VirusTotal
account, from the page *API key* of its profile. Without it the job fails and says so; the release
is published all the same.

A file that any scanner flags, or that could not be scanned, makes the job fail. The release
stays: the job is no condition of it. Look at the report of VirusTotal for the file. A single
scanner with a generic name for an installer or a program that is not signed is mostly a false
alarm, which is reported to the maker of that scanner; several, or a name of a known family, are
a reason to take the download off the release until it is understood. To scan a release again,
for when a scanner changed its mind, start the workflow *Release* by hand with the tag in *scan*;
the section of the release is replaced. The same runs on your computer with
`./build/Scan-Release.ps1`, which says at its head how.

Tags with a suffix, such as `v1.0.0-beta.1`, are published as pre-releases. To produce the same
archives locally, run `./build/Publish-Release.ps1 -Version 1.0.0`.
