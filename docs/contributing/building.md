# Building from source

Meerkat is built with the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) or newer, on Windows, on Linux or on a Mac.

```powershell
git clone https://github.com/dominique-boerner/meerkat.git
cd meerkat
dotnet build Meerkat.slnx
dotnet test Meerkat.slnx
dotnet run --project src/Meerkat.App
```

To see how much of the code the tests cover, and which lines they miss:

```powershell
dotnet test tests/Meerkat.Tests --settings tests/coverage.runsettings --collect "Code Coverage" --results-directory coverage
```

The report is a Cobertura file under `coverage`. It counts the code of Meerkat itself, without the
tests, the sample plugin and what the build generates from XAML. The badge in the README shows the
figure for `main`; the workflow *Update GitHub Pages* measures it with every change there.

## Project structure

| Project | Purpose |
|---|---|
| `src/Meerkat.App` | The shell: status bar, panel, hotkeys, tray icon, settings, updates, widget hosting |
| `src/Meerkat.Abstractions` | Contracts and shared visual theme for widgets |
| `src/Meerkat.Platform` | What the shell needs from the operating system, as interfaces |
| `src/Meerkat.Platform.Windows` | How Windows does what `Meerkat.Platform` asks for |
| `src/Meerkat.Platform.Linux` | How Linux does it |
| `src/Meerkat.Platform.MacOS` | How macOS does it, through AppKit, Carbon and the Security framework |
| `src/Meerkat.Ssh` | SSH access through the OpenSSH client of the system, shared by the Docker and Server widgets |
| `src/Meerkat.Widgets.Docker` | The Docker widget |
| `src/Meerkat.Widgets.Git` | The Git widget for GitLab and GitHub |
| `src/Meerkat.Widgets.Server` | The Server widget for machines reachable over SSH |
| `src/Meerkat.Widgets.Services` | The Services widget for the status of external services |
| `src/Meerkat.Widgets.Notes` | The Notes widget with the scratchpad |
| `samples/Meerkat.Plugins.Sample` | A widget that is loaded as a plugin instead of being built in |
| `samples/Meerkat.Plugins.LogHints` | A plugin without a widget, which extends Meerkat with an action on what widgets report |
| `samples/Meerkat.Plugins.MachineDemo` | A plugin without a widget, which adds actions to the menu of every machine and reaches none of them |
| `templates/Meerkat.Templates` | The template `dotnet new meerkat-plugin` creates a plugin from |
| `tools/Docs` | Checks the documentation in `docs` and builds the pages of the website from it |
| `tools/Registry` | Checks the registry of plugins and builds the list the website publishes |
| `tests/Meerkat.Tests` | Unit tests (xUnit) of the shell and the widgets |
| `tests/Meerkat.Views.Tests` | Tests of the views, on a screen that only exists in memory |
| `tests/Meerkat.Platform.Tests` | Tests of what is the same on every system |
| `tests/Meerkat.Platform.Windows.Tests`, `.Linux.Tests`, `.MacOS.Tests` | Tests against the real system, each run on its own |

## Test environment for the Docker widget

`deploy/wsl` contains a cloud-init configuration that provisions a dedicated WSL distribution with
Docker Engine and a few demo containers:

```powershell
./deploy/wsl/New-MeerkatWsl.ps1
```

Afterwards select the distribution `Meerkat` in the Docker widget settings. Remove it again with
`wsl --unregister Meerkat`.

## Demo data for the Git widget

Set the environment variable `MEERKAT_GIT_DEMO=1` before starting Meerkat to fill the Git widget with
made-up pipelines and reviews. No account and no network access are needed, which helps when working
on the layout or taking screenshots.

## The pictures of the documentation

The pictures under `docs/images` are not screenshots. The tests of the views draw the windows of
Meerkat with sample data, in the dark and in the light look, and write them where the variable
`MEERKAT_DOCS_PICTURES` points:

```powershell
$env:MEERKAT_DOCS_PICTURES = "$PWD/docs/images"
dotnet test tests/Meerkat.Views.Tests --filter "FullyQualifiedName~DocsPicturesTests"
```

Run this after a change to what a window looks like, and commit the pictures with it. The scenes are
in `tests/Meerkat.Views.Tests/DocsPicturesTests.cs`; a new picture is a new test there.

What a view is built from is shown by the storybook at `/storybook/` of the website, a program for
the browser in `tools/Storybook`. A component is a file there, `Stories/<group>/<component>.xml`:
a comment that says what it is, with a line `@rule` for each rule and `@order` for its place,
and below it the XAML of the example. `Overview.xml` is the group itself. The tests draw every
story in both looks, and fail for a key of the theme or a control of the contracts that has no
story. `dotnet run --project tools/Storybook` starts it and says its address; that needs the
workload once, `dotnet workload install wasm-tools`. It is published with the website and is not
part of the solution.

## Where the website gets its parts from

The website describes what a user can install, so most of it is built from the last release and
not from `main`. The workflow in `pages.yml` builds it from two states of the repository:

| Part | Built from |
|---|---|
| The pages in `site` | the last release |
| The documentation, from `docs` with `tools/Docs` | the last release |
| The storybook, from `tools/Storybook` | the last release; from `main` as long as no release has it |
| The list of plugins, from `registry` with `tools/Registry` | `main` |
| The coverage for the badge of the README | `main` |

The last release is the newest tag `v<major>.<minor>.<patch>` that has a release and is no
pre-release. The workflow runs with every push to `main`, which changes the list of plugins and
the coverage and nothing else, and when a release is published. A change to `docs` or `site`
therefore reaches the website with the next release. For a correction that should not wait, start
the workflow by hand with *everything-from-main*: the website is then built from `main` as a
whole, until the next run builds it from the release again.

The animation at the top of the README, `docs/images/hero.svg`, is a drawing and not the program:
an editor, and in it the bar, a card and the action search as Meerkat shows them. It is edited by
hand. When the bar, a card or the action search change their look, the drawing follows.

## On Linux

The program for Linux is built from the project of the application:

```sh
git clone https://github.com/dominique-boerner/meerkat.git
cd meerkat
dotnet build src/Meerkat.App/Meerkat.App.csproj --configuration Release
src/Meerkat.App/bin/Release/net10.0/Meerkat
```

## On macOS

To build `Meerkat.app` yourself, take the
[.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) (`brew install dotnet`) and run, in
a clone of this repository:

```sh
./build/Publish-MacOS.sh
cp -R artifacts-macos/Meerkat.app /Applications/
open /Applications/Meerkat.app
```

`./build/Publish-MacOS.sh <version> x64` builds it for a Mac with an Intel processor from one with
Apple silicon, and the other way round with `arm64`. `artifacts-macos` also holds the app in a disk
image. A build of your own is signed ad hoc, not notarized: on the Mac it was built on it starts like
any app, a copy that was downloaded or passed on has to be let through once, with
`xattr -dr com.apple.quarantine /Applications/Meerkat.app` or under *System Settings → Privacy &
Security → Open Anyway*.

To macOS every build signed ad hoc is another program, so after each the keychain asks whether
Meerkat may read what the build before stored. A certificate that Apple issued and that stays the
same ends that. The *Apple Development* certificate is enough, which Xcode makes for any Apple
Account free of charge, under *Settings → Accounts → Manage Certificates*:

```sh
security find-identity -v -p codesigning
MACOS_SIGNING_IDENTITY="Apple Development: Jane Doe (ABCDE12345)" ./build/Publish-MacOS.sh
```

The first line lists the certificates of your keychain with their names. macOS asks once more when
Meerkat changes from one certificate to another, as from a release to a build of your own. A
certificate made with Keychain Access does not do: macOS keeps taking each build for another program.
