<p align="center">
  <img src="assets/logo/meerkat-tile.svg" width="112" height="112" alt="Meerkat logo">
</p>

<h1 align="center">Meerkat</h1>

<p align="center">
  <strong>Stay in the code.</strong><br>
  Meerkat keeps everything around your code in view and within reach, without leaving your editor:<br>
  a quiet status bar, an action search on a hotkey, and notes. For Windows, Linux and macOS.
</p>

<p align="center">
  <a href="https://github.com/dominique-boerner/meerkat/releases/latest"><img src="https://img.shields.io/github/v/release/dominique-boerner/meerkat?label=release" alt="Latest release"></a>
  <a href="https://github.com/dominique-boerner/meerkat/actions/workflows/ci.yml"><img src="https://github.com/dominique-boerner/meerkat/actions/workflows/ci.yml/badge.svg" alt="Check"></a>
  <a href="docs/contributing/building.md"><img src="https://img.shields.io/endpoint?url=https%3A%2F%2Fdominique-boerner.github.io%2Fmeerkat%2Fcoverage.json" alt="Test coverage"></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-blue.svg" alt="License: MIT"></a>
  <img src="https://img.shields.io/badge/platform-Windows%20%7C%20Linux%20%7C%20macOS-0078D4" alt="Platform: Windows, Linux and macOS">
  <img src="https://img.shields.io/badge/.NET-10-512BD4" alt=".NET 10">
</p>

<p align="center">
  <a href="#quick-start"><strong>Quick start</strong></a> ·
  <a href="https://dominique-boerner.github.io/meerkat/docs/">Documentation</a> ·
  <a href="#plugins">Plugins</a> ·
  <a href="CHANGELOG.md">Changelog</a>
</p>

<p align="center">
  <img src="docs/images/hero.svg" width="900" alt="In an editor, the status bar of Meerkat says All good. Then it names Docker and shows a card: orders-api ran out of memory. Ctrl+Alt+A opens the action search; a few letters and Enter twice restart the container, and the bar says All good again. The code is written on meanwhile.">
</p>

## Quick start

Take the download for your system from the
[latest release](https://github.com/dominique-boerner/meerkat/releases/latest):

| System | Download | |
|---|---|---|
| Windows 10 or 11, x64 | `Meerkat-<version>-win-x64-setup.exe`. Run it; it installs for you alone and does not ask for administrator rights. | [More](docs/install/windows.md) |
| Linux, x64 | `Meerkat-<version>-linux-x64-self-contained.tar.gz`. Extract it and start `Meerkat` in its folder. | [More](docs/install/linux.md) |
| macOS 14 or later | `Meerkat-<version>-osx-arm64.dmg` for Apple silicon, `-osx-x64.dmg` for Intel. Open it and drag Meerkat into *Applications*. | [More](docs/install/macos.md) |

Meerkat shows its status bar in the top right corner. From there on it is a matter of five hotkeys:

| Action | Default hotkey |
|---|---|
| Open or close the panel | `Ctrl+Alt+M` |
| Search actions | `Ctrl+Alt+A` |
| Hide or show Meerkat | `Ctrl+Alt+H` |
| Write a quick note | `Ctrl+Alt+N` |
| Add a task | `Ctrl+Alt+T` |

A download does not have to be taken on trust: every release comes with checksums, a statement of
where each file was built, and a list of what it is made of. See
[Verifying a download](docs/install/verifying-a-download.md).

## What it does

Around your code there is more than code: a container that crashed, a pipeline that failed, a server
whose disk fills up, a thought to keep for later. Each of them is a reason to leave the editor, for
a terminal, a browser or a note. Meerkat keeps all of it in view and within reach instead. As long
as everything works it is one quiet line in the corner of the screen, and it never takes the keyboard
focus from your editor.

- **Says what broke, and since when.** A card below the bar names the crashed container, the
  unreachable server, the failed pipeline or the vulnerable image. A click lets the bar grow into
  a panel with the details.
- **Lets you act from where you are.** A hotkey opens a search for actions above any window, so
  restarting a container on another machine takes a few keystrokes and no terminal.
- **Keeps what you would otherwise lose.** Another hotkey takes a quick note or a task, one line and
  Enter, into a scratchpad that is a plain Markdown file in a folder of yours.
- **Knows your machines.** A server is entered once, with the access your own SSH configuration
  already has, and every widget can use it: for its containers, its load and disks, its systemd
  services.
- **Comes with widgets** for Docker on this computer and on other machines, servers over SSH, the
  status of services, GitLab and GitHub, and notes.
- **Takes what only you have as a [plugin](#plugins).** Whatever else you would otherwise
  check by hand, such as a backup, a printer or a deployment of your own, becomes a widget in a
  repository of yours, built without the source of Meerkat.

**What it does with your access.** Meerkat has no telemetry and no account. It contacts GitHub to
look for its own updates, and otherwise only the servers and services you entered. Tokens and
passwords are kept in the Windows Credential Manager, on Linux in your keyring, on macOS in your login
keychain, never in the settings file. Other machines are read-only until you allow more for each of
them. [All of it](docs/use/privacy.md) is on one page.

## A look at it

**Act without leaving your editor.** `Ctrl+Alt+A` finds what the widgets can do. Actions that change
something ask before they touch another machine, and cannot be chosen where you only allowed reading.

<picture>
  <source media="(prefers-color-scheme: light)" srcset="docs/images/action-search-light.png">
  <img src="docs/images/action-search-dark.png" width="720" alt="The action search asking which container to restart, with the containers of three machines">
</picture>

**Know what is in your images.** The Docker widget scans the images of your containers with Trivy,
on this computer and on the machines you choose, and reports critical vulnerabilities in the status
bar.

<picture>
  <source media="(prefers-color-scheme: light)" srcset="docs/images/docker-security-light.png">
  <img src="docs/images/docker-security-dark.png" width="640" alt="The Security tab of the Docker page with the images of two systems and their findings">
</picture>

**Set up once.** Other machines are entered a single time and chosen by each widget. Every change
applies at once, and everything is kept in one readable file.

<picture>
  <source media="(prefers-color-scheme: light)" srcset="docs/images/settings-light.png">
  <img src="docs/images/settings-dark.png" width="720" alt="The settings window on its page General">
</picture>

The pictures show sample data, in the dark or the light look, whichever your GitHub is set to. Meerkat has both.

## Documentation

The [documentation](https://dominique-boerner.github.io/meerkat/docs/) is on the website, and as
Markdown in [`docs`](docs/README.md):

- **Install** on [Windows](docs/install/windows.md), [Linux](docs/install/linux.md) or
  [macOS](docs/install/macos.md), and [verify a download](docs/install/verifying-a-download.md)
- **Use** [the status bar and the panel](docs/use/status-bar-and-panel.md),
  [the action search](docs/use/action-search.md), [the settings](docs/use/settings.md),
  [other machines](docs/use/machines.md) and [updates](docs/use/updates.md)
- **The widgets**: [Docker](docs/widgets/docker.md), [Git](docs/widgets/git.md),
  [Server](docs/widgets/server.md), [Services](docs/widgets/services.md) and
  [Notes](docs/widgets/notes.md)
- **Build on it**: [plugins](#plugins), [building from source](docs/contributing/building.md) and
  [releases](docs/contributing/releasing.md)

What changed from version to version is in the [changelog](CHANGELOG.md).

## Plugins

Every setup has something nobody else has: a backup that runs at night, a machine that has to be
woken, a deployment script of your own. A plugin gives it a place next to what Meerkat comes with. It
adds a widget of its own, or adds to what is there: an action on a failed pipeline, an entry in the
menu of a machine or of a note. It is built in a repository of yours, against a package from
nuget.org, without the source of Meerkat:

```powershell
dotnet new install DominiqueBoerner.Meerkat.Templates
dotnet new meerkat-plugin -n Acme.Deploys
dotnet build -t:InstallPlugin
```

- [Plugins](docs/plugins/README.md) says what a plugin can add and how it works.
- [Build your first widget](docs/plugins/first-widget.md) goes step by step from the template to a
  complete widget.
- [Giving a plugin to others](docs/plugins/publishing.md) gets it
  [listed](docs/plugins/publishing.md#getting-listed), so that Meerkat installs it from its settings,
  or into [a list of your own](docs/plugins/publishing.md#a-list-of-your-own) for a team.

Plugins run with all your rights, like any program you start. Only install those you trust.

## Building from source

With the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0), on Windows, on Linux or
on a Mac:

```powershell
git clone https://github.com/dominique-boerner/meerkat.git
cd meerkat
dotnet build Meerkat.slnx
dotnet test Meerkat.slnx
dotnet run --project src/Meerkat.App
```

[Building from source](docs/contributing/building.md) tells what each project is for and how to get
data to try the widgets with; [Releases](docs/contributing/releasing.md), how a release is made.

## Contributing

Bug reports, ideas and pull requests are welcome. [CONTRIBUTING.md](CONTRIBUTING.md) tells how to
report something, what a change should come with, and when a widget is better off as a plugin. How to
report a vulnerability is described in [SECURITY.md](SECURITY.md).

## License

Meerkat is released under the [MIT License](LICENSE).
