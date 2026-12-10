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
  <a href="https://github.com/dominique-boerner/meerkat/actions/workflows/ci.yml"><img src="https://github.com/dominique-boerner/meerkat/actions/workflows/ci.yml/badge.svg" alt="CI"></a>
  <a href="#building-from-source"><img src="https://img.shields.io/endpoint?url=https%3A%2F%2Fdominique-boerner.github.io%2Fmeerkat%2Fcoverage.json" alt="Test coverage"></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-blue.svg" alt="License: MIT"></a>
  <img src="https://img.shields.io/badge/platform-Windows%20%7C%20Linux%20%7C%20macOS-0078D4" alt="Platform: Windows, Linux and macOS">
  <img src="https://img.shields.io/badge/.NET-10-512BD4" alt=".NET 10">
</p>

<p align="center">
  <a href="#quick-start"><strong>Quick start</strong></a> ·
  <a href="#features">Features</a> ·
  <a href="#usage">Usage</a> ·
  <a href="#writing-widgets">Plugins</a> ·
  <a href="CHANGELOG.md">Changelog</a>
</p>

<p align="center">
  <img src="docs/images/meerkat.gif" width="920" alt="The status bar is one quiet line, shows a card when a pipeline fails, and the action search runs the pipeline again">
</p>

## Quick start

These steps are for Windows 10 or 11. For the Docker widget, Docker Engine runs inside a WSL 2
distribution; Docker Desktop is not required. On Linux, take one of the archives of the release
instead, see [On Linux](#on-linux); on a Mac, the disk image, see [On macOS](#on-macos).

1. Download `Meerkat-<version>-win-x64-setup.exe` from the
   [latest release](https://github.com/dominique-boerner/meerkat/releases/latest) and run it. It
   installs for you alone and does not ask for administrator rights.
2. Press `Ctrl+Alt+M` for the panel and `Ctrl+Alt+A` to search actions.

There are archives as well, for those who prefer to extract Meerkat anywhere and run it. The smaller
one without `-self-contained` needs the
[.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0). More under
[Requirements](#requirements) and [Installation](#installation).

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
- **Takes what only you have as a [plugin](#writing-widgets).** Whatever else you would otherwise
  check by hand, such as a backup, a printer or a deployment of your own, becomes a widget in a
  repository of yours, built without the source of Meerkat.

**What it does with your access.** Meerkat has no telemetry and no account. It contacts GitHub to
look for its own updates, and otherwise only the servers and services you entered; the image scan
lets Trivy fetch its vulnerability database, and the list of plugins others built is read from the
website of Meerkat, and a plugin fetched from where the list says, when you ask for it. Tokens and passwords are kept
in the Windows Credential Manager, on Linux in your keyring, on macOS in your login keychain, never in the settings file. Other machines are read-only until you
allow more for each of them. A plugin you install runs with your rights and can read
what the widgets report, so only install those you trust.
## A look at it

**Act without leaving your editor.** `Ctrl+Alt+A` finds what the widgets can do. Actions that change
something ask before they touch another machine, and cannot be chosen where you only allowed reading.

<img src="docs/images/action-search-targets.png" width="700" alt="The action search asking which container to restart, with the containers of three machines">

**Know what is in your images.** The Docker widget scans the images of your containers with Trivy,
on this computer and on the machines you choose, and reports critical vulnerabilities in the status
bar.

<img src="docs/images/docker-security.png" width="700" alt="The Security tab of the Docker page with the images of three systems and their findings">

**Set up once.** Other machines are entered a single time and chosen by each widget. Every change
applies at once, and everything is kept in one readable file.

<img src="docs/images/settings-docker.png" width="700" alt="The Docker page of the settings with a machine that is read-only and scanned">

The pictures show sample data.

## Contents

- [Quick start](#quick-start)
- [Features](#features)
- [Requirements](#requirements)
- [Installation](#installation)
- [Usage](#usage): [action search](#action-search), [configuration](#configuration), [other machines](#other-machines), [updates](#updates)
- The widgets: [Docker](#docker-widget), [Git](#git-widget), [Server](#server-widget), [Services](#services-widget), [Notes](#notes-widget)
- [Building from source](#building-from-source)
- [Writing widgets](#writing-widgets)
- [Releases](#releases)
- [Contributing](#contributing)
- [License](#license)
## Features

**Shell**

- *Status bar*: always on top. It names the widgets that report a problem and counts the others in
  one chip (*✓ 4*); with the pointer on it, it shows one chip per widget. *Always show all sources*
  in the settings keeps them all in view. A click opens the panel without taking the
  keyboard focus away from the application you work in
- Errors appear as cards below the status bar with their age; a click on a card opens the page of the
  widget that reported it. Warnings are only counted, so the bar stays small
- A card offers what there is to do about it, such as starting a crashed container or running a
  failed pipeline again; the button shows when the pointer is on the card
- *Panel*: the status bar grows into it, with a global hotkey or a click, and shrinks back into the
  bar when you close it. The chips of the bar are its tabs, so a click on a chip opens the page of
  that widget; it grows towards the middle of the screen from wherever the bar is, and stays open
  next to your work until you close it
- A second hotkey hides and shows Meerkat entirely; hidden widgets stop polling
- *Action search*: a third hotkey opens a search field above whatever you work in that finds what the
  widgets can do, such as restarting a container, running a failed pipeline again or opening a
  terminal on a server, and does it without the panel
- Tray icon with quick access to the panel, the settings and exit. It carries a red dot for as long
  as a widget reports an error, also while the status bar is switched off
- Per-monitor DPI aware; choose the monitor the status bar and the panel appear on
- A failing widget is suspended and can be restarted without affecting the shell or other widgets
- Updates itself from GitHub releases, with checksum verification and installation on request
- Takes further widgets as plugins: folders in a plugins folder, built without the source of Meerkat
- Plugins can also extend what is there instead of adding a widget: a widget can let them read what
  it reports and shows the actions they offer on it, such as finding the reason a run failed. A plugin can also add entries to
  the menu of a note

**Docker widget**

- Lists all containers of a WSL distribution, on Linux those of the computer itself, with status,
  CPU and memory usage
- Shows the containers of other machines as well, reached over SSH, one section per machine that
  can be folded up
- Start, stop and restart containers from the panel; other machines are read-only unless you allow it
- Live log viewer with text filter, stdout/stderr toggles, pause, and a bounded line buffer
- Reports a container that crashed, with its exit code or that it ran out of memory; a container
  you stopped yourself, with `docker stop` or from anywhere else, is not reported
- Warns about containers stuck in a restart loop and reports an unreachable WSL distribution, host
  or Docker daemon as an error
- Scans the images of your containers for known vulnerabilities with Trivy, once a day and whenever
  a new image appears, and reports critical ones with the image they come from and what fixes them

**Git widget**

- Shows the pipelines of your GitLab projects or the workflow runs of your GitHub repositories,
  one row per branch, with status and age: the newest ones, the newest of every project and every
  branch whose latest run failed, unless it is merged already or it is a tag and a newer tag succeeded
- Explains failed runs with their stages, a link to the job log and a retry button
- Lists merge or pull requests waiting for your review and the ones you opened
- Shows the pipeline schedules of your GitLab projects, or the workflows GitHub starts on a
  schedule, with the result of their last run, whoever owns them and whatever ran on the branch
  since
- One layout for both providers; only the vocabulary changes
- Reports failed pipelines and failed scheduled runs as an error and waiting reviews as a hint
- Shares its pipelines with plugins, with the end of the log of the jobs that failed, and shows
  the actions they offer on a run that failed, and what these said, right on its row
- Keeps the last data visible when the token expires or a rate limit is hit, and says so

**Server widget**

- Monitors Linux machines over SSH: reachability, CPU with a 30-minute history, load, memory, disk
  usage and the state of systemd services
- Uses the OpenSSH client of the system, so your `~/.ssh/config`, SSH agent and `known_hosts` apply
- Reports unreachable hosts and nearly full disks, and refuses to connect when a host key changed
  until you have verified the new one
- Opens a terminal session on a host with one click

**Services widget**

- Watches the external services your work depends on, such as GitHub, npm, Docker Hub or Maven
  Central, by reading their status pages
- Shows a disturbance in the status bar with the incident, its latest update and the affected
  components, so a failing pull or push explains itself
- Also checks any address by its HTTP status, or any JSON endpoint by a value you name

**Notes widget**

- Notes as plain Markdown files in a folder of your choice, shown rendered and edited block by block
- Folders, as deep as you like, to sort the notes into: subfolders on disk, moved by dragging
- Links from one note to another, written as `[[Name]]`, and to websites; a click follows them
- A search over the titles and the text of all notes that shows the line it found, on the page and
  in the action search
- A scratchpad that collects tasks and quick notes; a global hotkey opens a small input field above
  whatever you are working on, so you never have to leave it to write something down
- Quick notes are stamped with the time and grouped by day; completed tasks are tidied up on the
  next day
- Optionally keeps the tasks in view below the status bar

## Requirements

| | |
|---|---|
| Operating system | Windows 10 or 11, x64; Linux, x64, see [On Linux](#on-linux); or macOS 14 or later, see [On macOS](#on-macos). The rest of this table is about Windows. |
| Runtime | [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) (not needed for the self-contained download) |
| Docker widget | WSL 2 with Docker Engine installed **inside** a distribution. Docker Desktop is not required. For other machines: the OpenSSH client of Windows and an SSH user who may use Docker on the host. |
| Git widget | A personal access token for GitLab (gitlab.com or self-managed) or GitHub (github.com or Enterprise Server) |
| Server widget | The OpenSSH client that ships with Windows (`ssh.exe`) and SSH access to the hosts; the hosts must run Linux |

## Installation

Take one of these from the [releases page](https://github.com/dominique-boerner/meerkat/releases/latest):

- **The setup**, `Meerkat-<version>-win-x64-setup.exe`. It bundles the runtime, installs into your
  own profile without administrator rights, adds Meerkat to the Start menu and to *Installed apps*,
  from where it can be removed again. Removing it leaves your settings in place.
- **An archive**, to extract anywhere and run `Meerkat.exe` from:
  - `Meerkat-<version>-win-x64.zip` requires the .NET 10 Desktop Runtime
  - `Meerkat-<version>-win-x64-self-contained.zip` bundles the runtime

Meerkat shows its status bar in the top right corner, from where you can move it anywhere, and adds
an icon to the notification area. To have Meerkat start with Windows, switch that on in the settings
under *General*.

### On Linux

Meerkat runs on Linux from the same source. From release 2.2.0 on, a release has two archives for
Linux, x64, next to the downloads for Windows:

- `Meerkat-<version>-linux-x64.tar.gz` requires the
  [.NET 10 Runtime](https://dotnet.microsoft.com/download/dotnet/10.0)
- `Meerkat-<version>-linux-x64-self-contained.tar.gz` bundles the runtime

Extract one and start the program in its folder:

```sh
tar -xzf Meerkat-<version>-linux-x64-self-contained.tar.gz
Meerkat-<version>-linux-x64-self-contained/Meerkat
```

It can be built as well, with the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0):

```sh
git clone https://github.com/dominique-boerner/meerkat.git
cd meerkat
dotnet build src/Meerkat.App/Meerkat.App.csproj --configuration Release
src/Meerkat.App/bin/Release/net10.0/Meerkat
```

CI builds and starts Meerkat both ways on Ubuntu, on a screen that only exists in memory. On a real
desktop it is tried less than on Windows; [say](https://github.com/dominique-boerner/meerkat/issues/new/choose)
what does not work there.

What differs from Windows:

- **Docker** is the one of the computer itself, without WSL. Your user must be allowed to use it
  without `sudo`.
- **Secrets** such as access tokens are kept in your keyring (GNOME Keyring, KWallet) through
  `secret-tool` of libsecret. On Ubuntu that is the package `libsecret-tools`.
- **Settings** and the error log are in `~/.config/Meerkat`, **plugins** in
  `~/.local/share/Meerkat/plugins`.
- **Updates** are not installed by Meerkat itself: download the archive of the new release, or fetch
  the source again and build it.
- **Shortcuts** are asked of the desktop. Where it grants none, bind keys of the desktop to what a
  running Meerkat can be told: `Meerkat toggle` opens or closes the panel, `Meerkat search` opens the
  action search. The entry in the start menu offers these as actions.
- **Starting when you sign in**, a setting under *General*, writes an entry to `~/.config/autostart`.
- **Hiding Meerkat from screen sharing** is not available: neither X11 nor Wayland lets a window
  ask to be left out of what is captured.

### On macOS

Meerkat runs on macOS 14 or later, which is what .NET 10 supports, on Apple silicon and on Intel,
from the same source. A release has two disk images for macOS next to the other downloads; the
releases up to 2.7.0 have none:

- `Meerkat-<version>-osx-arm64.dmg` for a Mac with Apple silicon
- `Meerkat-<version>-osx-x64.dmg` for a Mac with an Intel processor

Open the one for your Mac and drag Meerkat into *Applications*. The app brings the .NET runtime
along and needs nothing installed to run. It is signed with the Developer ID certificate of the
author and notarized by Apple, so macOS opens it as it opens any app that was downloaded: it asks
once whether to open it, and names who it is from.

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

It was tried on one Mac with Apple silicon, and the build for Intel on the same Mac under Rosetta.

What differs from Windows:

- **The tray icon** is in the menu bar. A click on it opens the panel right below it, as menus of the
  menu bar open; a right click, or a click with the Control key, shows its menu. Where the status
  bar is switched off, the hotkey opens the panel there as well. Meerkat is in neither the Dock nor
  the app switcher. While a widget reports an error the whole icon is red, in place of the red dot:
  the menu bar gives its icons their colour and leaves no room for a mark in another.
- **Shortcuts** are the same keys, and Meerkat names them as the keyboard does: `Ctrl+Alt+M` is ⌃⌥M,
  Control and Option. They are hotkeys of the system and need no permission under *Privacy &
  Security*. The settings file keeps the names it has on Windows, where `Win` means the Command key.
- **Docker** is the `docker` of the computer itself, from Docker Desktop, OrbStack, Colima or Rancher
  Desktop. Meerkat also finds it, and `trivy`, in the folders of Homebrew and of these apps when it was
  started from the Finder, which does not hand on the PATH of your shell.
- **Secrets** such as access tokens are kept in your login keychain, as passwords of the service
  *Meerkat*. Keychain Access shows them. The releases are signed with one certificate, so a new one
  reads what the one before stored. A build of your own is signed anew each time, so after one macOS
  may ask once whether Meerkat may read what an earlier build stored, unless it is signed with a
  certificate of yours, see above.
- **Settings** are in `~/Library/Application Support/Meerkat`, **plugins** in
  `~/Library/Application Support/Meerkat/plugins`, the error log in `~/Library/Logs/Meerkat`.
- **Notes** that are deleted go to the trash of the Finder, which can put them back.
- **A terminal on a server** opens in Terminal, or in the app you open `.command` files with.
- **Updates** are not installed by Meerkat itself: download the disk image of the new release and
  drag Meerkat into *Applications* again, over the one that is there.
- **Starting when you sign in**, a setting under *General*, writes a launch agent to
  `~/Library/LaunchAgents`; System Settings lists it under *General → Login Items*.
- **Notifications** are those of macOS, and only come from Meerkat.app, not from a build started with
  `dotnet run`. The first one makes macOS ask whether Meerkat may show any; without that the status
  bar can be switched off, but nothing tells what broke. System Settings → *Notifications* →
  *Meerkat* is where that is changed.
- **Hiding Meerkat from screen sharing** is not offered: since macOS 15, screen sharing and recordings
  through ScreenCaptureKit show the windows of an app even where it asks to be left out.
- **Animations** follow *Reduce motion* under *Accessibility → Display*.

### Verifying a download

The downloads for Windows are not signed with a code signing certificate yet. Windows therefore asks
before it runs the setup, under *Windows protected your PC*; *More info* leads to *Run anyway*. The
disk images for macOS are signed and notarized, see [On macOS](#on-macos). On no system do you have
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

How to report a vulnerability is described in [SECURITY.md](SECURITY.md).

## Usage

| Action | Default hotkey |
|---|---|
| Open or close the panel | `Ctrl+Alt+M` |
| Search actions | `Ctrl+Alt+A` |
| Hide or show Meerkat | `Ctrl+Alt+H` |
| Write a quick note | `Ctrl+Alt+N` |
| Add a task | `Ctrl+Alt+T` |

The status bar:

- Click it to open or close the panel, or click a card to open the panel on the page it belongs to.
- Put away a card you have seen with the cross that appears under the pointer, or right-click it to
  mute it for an hour or until tomorrow. It stays away until its alert is over or has something new
  to say. The chip in the bar keeps its colour meanwhile, as an outline: filled means news, outlined
  means known.
- Drag it by the handle at its end to move it, for example away from the buttons of maximized
  windows. Its place is remembered relative to the screen, so it is the same on every monitor and
  resolution.

The panel:

- It stays open while you work in other windows, and closes when you press `Esc` inside it, press
  the hotkey again or use its close button.
- Drag its tabs up or down to change the order of the widgets; the chips in the status bar follow.
- Drag its left edge to change the width, for example to read long log lines; a double-click on the
  edge restores the default.

Opening the panel and hiding Meerkat are also available from the tray icon.
### Action search

`Ctrl+Alt+A` opens the action search above any window. Type a few letters of what you want to do;
they need not be a whole word. `↑` `↓` choose, `Enter` runs, `Esc` takes back one step and closes the
search from the first one.

- An action whose name ends in `…` asks in a second step what to apply it to, such as a container.
- Actions that change something cannot be chosen for machines that are read-only, and ask before
  they touch another machine.
- A success is said and the search closes; a failure stays and leads to the page of its widget.
- A text from a note finds the note right away: the notes that hold what you typed are listed below
  the actions with the line it was found in, and `Enter` opens the one selected.
- Text that matches no action and no note can be saved as a quick note with `Enter`.
- The actions used last are listed first while the field is empty.
- Among them: start, stop and restart a container and show its logs; run a failed pipeline again or
  open its log, with a choice of pipeline when several failed; open a terminal on a server; check all
  servers or all services at once; and open the status page of a service.

Every widget brings its own actions, plugins included. The hotkey is set on the *Shortcuts* page of the
settings.

### Configuration

Open the settings from the tray icon or the gear button in the panel. There is nothing to save:
every change is stored and applied the moment you make it. The window grows when you drag its right or
lower edge, and opens at that size the next time.

- *General* holds what concerns Meerkat as a whole: starting with Windows and the monitor Meerkat
  appears on. *Hide Meerkat from screen sharing* keeps all of its windows out of what others see of
  your screen, in a call or a recording, while you go on seeing them; your own screenshots leave
  Meerkat out as well then. What few change, such as the opacity of the status bar, is folded away
  under *Advanced settings*. The fold says how many of its settings differ from what Meerkat starts
  with, marks those, and sets them back with *Reset to defaults*.
- *Shortcuts* holds all hotkeys: those of Meerkat and those the widgets bring.
- *Machines* is where other machines are entered, once for all widgets: name, address, user, port
  and how to sign in. See [Other machines](#other-machines).
- *About* says which version runs and holds everything about updates: looking for one, the release
  notes of a newer version, and how updates are looked for. See [Updates](#updates).
- Every widget has a page of its own, with the switch that turns the widget on and off. A widget
  that is switched off offers no settings and no hotkeys until it is switched on again; what was set
  for it is kept.

Everything is stored as JSON in `%AppData%\Meerkat\settings.json`, which *settings.json* at the
foot of the list of pages opens. A few values are only found there, such as exact polling intervals
(`CustomListIntervalSeconds` and its siblings) or the number of log lines kept (`MaxLogLines`).
Meerkat takes over what you save in the file right away. Errors are logged to
`%AppData%\Meerkat\error.log`, which *Open log* on the *About* page opens; the line below it names
the version, the system and the runtime, for a report of a problem.

### Other machines

The Docker and Server widgets reach other machines over SSH, through the OpenSSH client of the system,
so your `~/.ssh/config`, the SSH agent and `known_hosts` apply as they do in a terminal. A machine is
entered once on the *Machines* page of the settings; the pages of the widgets then only choose what
the machine is used for.

- Hosts from your `~/.ssh/config` are offered by name; for others enter host name, user and port.
- Meerkat signs in with the keys your SSH agent or configuration provides, with a key file you
  pick, or with a password. A password is stored in the Windows Credential Manager (on Linux in your keyring, on macOS in your login keychain) under
  `Meerkat:machine/...`, never in `settings.json`; where the machine allows it, a key is the safer
  choice. It is kept for the address, port and user it was entered for: change one of them and
  Meerkat asks for it again.
- *Connect and check* verifies the entries with a first connection. For a machine that is not in
  `known_hosts` yet, Meerkat first shows the fingerprint of its key and stores it only once you
  confirmed it. Hosts already known there are connected to without a question. Meerkat only connects
  while the key stays the same.
- Hosts entered in earlier versions, separately for Docker and Server, are moved to this list the
  first time the new version starts; a host both widgets knew becomes one machine.

### Updates

Meerkat keeps itself up to date. At startup and once a day it asks the GitHub API for the releases of
this repository, downloads a newer version in the background and verifies it against the published
SHA-256 checksum. A version that carries a [signing key](docs/signing-updates.md) also requires that
checksum file to be signed with it. Nothing is installed without your consent:

- A hint below the status bar and a dot on the tray icon show that an update is ready. While a
  widget reports an error, the dot of the error stands in its place.
- A card in the panel offers to restart and install now, or to install when Meerkat exits.
- The *About* page of the settings shows the release notes and lets you turn off the automatic
  check or the background download and switch to the pre-release channel.

The update check contacts `api.github.com` and `github.com` and sends no data besides the request
itself. Apart from it, Meerkat only uses the network for the Git, Server and Services widgets once you have
configured them, and only to reach the servers you entered, and for the list of plugins others
built, which the settings read from `dominique-boerner.github.io` when you ask for it, and for a
plugin you install from that list, which is fetched from the address its entry names. Updating is only available in the
published single-file builds. Where `Meerkat.exe` lies in a folder only administrators may change,
such as `C:\Program Files`, Windows asks for administrator rights when the update is installed.
With those rights Meerkat checks the download once more by itself, and it looks for it in the profile
of the account that confirmed, so that has to be the account Meerkat runs under.

A Meerkat that was installed with the setup updates itself the same way, and then corrects the
version Windows lists under *Installed apps*. A package manager that reads the version from there
therefore sees what is installed, and running a newer setup over it works as well.

### Docker widget

On Windows the widget talks to Docker exclusively through `wsl.exe`, for example
`wsl -d <distribution> --exec docker ps -a --format json`. Select the distribution in the settings;
by default the WSL default distribution is used. On Linux it runs the `docker` of the computer
itself. The user Meerkat runs the commands as must be
allowed to use Docker without `sudo`.

*Refresh* sets how often Docker is asked: *Fast* lists containers every 2 seconds, *Normal* every 5
and *Economical* every 15. Other machines are asked less often on their own, every 10, 20 or 60
seconds, because every request opens an SSH connection.

A container that ends on its own while Meerkat watches is reported as crashed, with a card in the
status bar, until it runs again or is removed. To tell a crash from a stop, Meerkat asks Docker for
the latest events of that container: an end that `docker stop`, `kill` or `restart` asked for is not
a crash, and neither is a container that finished with exit code 0. What ended before Meerkat
started, or while Docker itself was restarted, is not reported.

To see the containers of another machine, enter it under [Machines](#other-machines) and add it
with *+ Add a machine …* on the Docker page. Meerkat then runs the docker CLI on that machine.
Nothing is installed there unless you ask for it, and no port besides SSH is used.

- The user you sign in with must be allowed to use Docker there, which usually means being in the
  `docker` group. Bear in mind that this is close to root access to the host.
- A machine is read-only by default: you see containers, figures and logs, but cannot start, stop or
  restart anything. Allow that under *Edit* if you want it.

#### Scanning images for vulnerabilities

The *Security* tab of the Docker page lists the images your containers were created from and what
[Trivy](https://trivy.dev) finds in them. The scan runs on the machine the images are on, be it the
WSL distribution or another machine, so no image is copied anywhere.

- Meerkat uses a Trivy that is already installed. Where there is none, *Install Trivy* on the tab or
  in the settings downloads a fixed release from Trivy's GitHub releases, checks it against a
  checksum that is part of Meerkat, and puts it into `~/.local/share/meerkat/trivy` of the user
  Meerkat works as. That needs no root rights and changes nothing else on the machine; delete the
  folder to remove it again.
- All images are scanned once a day at the time set in the settings, and a new image as soon as it
  appears. This computer is not scanned while it runs on battery unless you ask for a scan.
- Another machine is only scanned if you switch that on under *Edit*. A scan takes some of its
  processor time, which is why it is off by default.
- Vulnerabilities from the severity you choose, critical by default, are reported in the status bar.
  Select an image on the tab to see which package to update to which version. By default only
  vulnerabilities with an available fix are shown, because the others leave nothing to do.
- The crossed-out eye next to a vulnerability ignores it: it is taken out of the counts and reports on every system. Ignored ones are
  listed in the settings and can be restored there.
- Results are kept in `%LocalAppData%\Meerkat\docker-image-scans.json` and can be deleted at any time.

### Git widget

Open the settings, choose *Git*, pick the provider and enter a personal access token:

| Provider | Token | Needed for |
|---|---|---|
| GitLab | Scope `read_api` | Everything except retrying pipelines, which needs `api` |
| GitHub | Classic token with scopes `repo` and `workflow` | Private repositories and re-running failed jobs |

*Test connection* signs in and loads your projects; add the ones to watch with *+ Add a project …*
(*+ Add a repository …* on GitHub). Once signed in, *Change* opens the sign-in again. For a
self-managed GitLab or GitHub Enterprise Server, enter its address as *Server URL* under *Advanced
settings*. Only `https` addresses are accepted, because the token is sent with every request.

**Behind Cloudflare Access.** A server that sits behind Cloudflare Access also needs a service
token, which a policy of the application has to allow (action *Service Auth*). Open *Behind
Cloudflare Access* in the Git settings, enter client ID and client secret, and test the connection.
The client ID is saved in `settings.json` as `CloudflareAccessClientId`. The client secret is kept
where the access token is, once a connection proved that it works, under
`Meerkat:git/cloudflare-access/<host>:<port>`, such as
`Meerkat:git/cloudflare-access/git.example.com:443`. The name binds the secret to that server: after
changing the server URL it is not sent to the new one. Both are sent over `https` only. *Remove
stored token* removes the client secret too.

The access token is stored in the Windows Credential Manager (on Linux in your keyring, on macOS in your login keychain) under
`Meerkat:git/...`, never in `settings.json`. The widget only talks to the server you configured, with one exception: where that
server keeps the log of a job elsewhere, as GitHub does, the log is loaded from there over `https`,
without your access token or service token.

A click on a row opens it in the browser. Every row has a menu, behind the *⋯* that appears under
the pointer and behind a right click: it opens the row in the browser, copies its link and, for a
pipeline that failed, opens the log of the job or retries it. What plugins offer on a failed run is listed there
as well, under the name of the plugin; the answer is shown below the run.

Plugins you installed can read what this widget knows: the
pipelines it shows, and for one that failed its stages and the last 40 lines of the log of up to
three jobs that failed. The log is fetched when a plugin asks for it, not before. There is nothing
to switch on for that; up to Meerkat 2.1 there was. What looks like a token or a password in a log is replaced by `[hidden]` before
it is handed on, but a log may still hold what you would not want passed on, and a plugin that
reads it may send it elsewhere.

What a plugin offers on a failed run, such as *Why did it fail?*, is in the menu of the run. Choosing
it hands the report of the run to the plugin, and what the plugin said is shown below the run until
you dismiss it or the run passes.

For plugins: a run that failed is reported with the kind `pipeline-failed`, the list of all runs
with `pipelines`, and a server that cannot be reached or refuses the token with
`git-connection-failed`.

### Server widget

Enter the machine under [Machines](#other-machines), then open the *Server* page of the settings
and add it with *+ Add a machine …*. If the key of a machine changes later, the machine is blocked
and the panel shows the new fingerprint for you to verify.

Each check is a single SSH call that reads `/proc`, `df` and `systemctl is-active`. Nothing is
installed or changed on the machine. Per machine you can list the systemd services to watch and set
the disk usage at which Meerkat shows a hint or an error. *Refresh* sets how often the machines are
checked: every 15, 30 or 120 seconds.

A machine that is switched off from time to time can be ticked as *May be switched off*. While
nothing answers at its address it is then shown grey as off, without a notice. A refused sign-in, a
changed host key or a full disk are reported as for any other machine.

### Services widget

Open the settings, choose *Services* and add a service, either one of the suggestions or your own
with one of three templates:

| Template | What is requested | How the state is read |
|---|---|---|
| Status page | `<address>/api/v2/summary.json` of a status page that offers the Statuspage API | The page's indicator, the current incident, its latest update and the components |
| HTTP status | The address as given | A success status code (2xx) is fine; any other code or no answer is an outage |
| Custom JSON | The address as given | A value at a path such as `status.indicator`, compared with the values you list for green and yellow; anything else is red |

*Test* sends the request once and shows what Meerkat makes of the answer. Not every status page
offers the Statuspage API, GitLab.com for one does not; use one of the other templates there.

A disturbance appears as a card in the status bar. *Mute until resolved* takes it out of the status
bar until the service is fine again. If an endpoint cannot be reached, the service keeps the state
last learned and the page says that the check failed; only for the *HTTP status* template that means
an outage. Each check is a single GET request, by default every five minutes, and nothing is sent
along.

### Notes widget

Every note is a Markdown file in `Documents\Meerkat\Notes`; the folder can be changed in the
settings. The page in the panel shows a note rendered. Click a block to edit its Markdown, click
elsewhere or press `Esc` to finish; check boxes can be ticked directly. Changes are saved right away,
and changes made to the files by other programs show up on their own.

Notes can be sorted into folders, and folders into folders. A folder is a subfolder of the folder
with the notes, so it is the same order in every other tool; hidden folders and those starting with a
dot, such as `.git`, are left out. Click a folder in the list to show or hide what is in it; the
number next to it says how many notes it holds. The buttons above the list add a note or a folder at
the top level and close all folders at once. What a plugin added to the menu of a note stands in a
part of its own there; it gets the note you chose it on, and says at the top right of the page how it went. The menu of a folder, behind *⋯* or a right click, adds a note or a subfolder inside it, renames
it, opens it in Explorer, moves it or deletes it. A folder that is not empty asks first; it goes to the
recycle bin with everything in it. While a folder has the keyboard focus, `Ctrl+N` adds a note to it,
`F2` renames it and `Del` deletes it.

To move a note or a folder, drag it onto a folder, next to a note to sort it in where that note is, or
beside the list to bring it back to the top level. A closed folder opens when something is held over
it for a moment. *Move to* in the menu does the same without dragging. The order within a folder is
not yours to set: folders are listed by name, notes with the one changed last first.

Drag the line between the list and the note to give long names more room; the width is remembered,
and a double click on the line puts it back.

The folders a note is in are shown next to its title. The search looks through the notes of all
folders, marks what it found and says which folder the note is in.

The page can be used with the keyboard alone. While editing, `Ctrl+Enter` saves the block and starts
a new one right below it, `Tab` and `Shift+Tab` move to the next and the previous block, and so do the
arrow keys from the last and the first line. `Esc` ends the editing and leaves the block selected:
the arrow keys then move from block to block and `Enter` opens one again.

A list can have items below its items: one that is indented further than the item above it is shown
one level in, up to four levels, whether you indent with two spaces, four or a tab. On a list item,
`Tab` moves it one level in and `Shift+Tab` one out, with every item of a selection; where an item is
as far in or out as it can be, the two keys go on to the next and the previous block as elsewhere. A
task is checked on its own, whatever is below it.

A note can link to other notes and to websites, and a click on a link follows it instead of opening
the block:

- `[[Plan]]` leads to the note with that title, as in other tools that keep notes in a folder. The
  title is looked for next to the open note first and then in all folders, so the link keeps working
  when its note is moved; `[[Work/Plan]]` names the folders where two notes have the same title.
  `[[Plan|the plan]]` shows other words than the title. Hold the pointer over the link to see how
  the note begins, without opening it.
- A link to a note that is not there yet is shown muted with a dashed line. A click creates the note,
  next to the open one, so a note can be linked before it is written.
- `[the docs](https://example.org)` and an address on its own open in your browser, and are marked
  with an arrow because they leave Meerkat. Only `http` and `https` addresses are links.
- Type `[[` while editing and Meerkat offers the notes to link to, the ones changed last first. Keep
  typing to narrow them down, also by a few letters of a title or by a folder; the arrow keys choose,
  `Enter` or `Tab` writes the link and `Esc` closes the list. The last row creates a note with the
  title you typed, next to the open one, and links to it.
- Select words while editing and paste an address over them to make them a link to it.
- Rename or move a note or a folder in Meerkat, and the links to it are written anew in every note
  where they would lead nowhere or to another note otherwise. A link that names a note by its title
  alone finds a moved note by itself and stays as you wrote it. Files that are renamed in another
  program are not followed.
- Below a note stand the notes that link to it, each with the line that does; a click opens the note.
  Links in code are not counted.

The *scratchpad* is always there and cannot be deleted. It has two sections that Meerkat writes to:

- `Ctrl+Alt+T` opens an input field for a task, which is appended to **Tasks**.
- `Ctrl+Alt+N` opens the same field for a quick note, which goes on top of **Quick notes** with the
  time of day. Start the text with `[]` or `- ` to make it a task instead.

Press `Enter` to save and `Esc` to discard. Below those two sections the scratchpad is yours; Meerkat
never changes anything there. If you remove one of the headings, it is created again with the next
entry. Tasks you completed stay visible for the rest of the day and move to `archive.md` on the next
one, or are deleted if you prefer that.

The pin button of the scratchpad shows its tasks below the status bar; a click on them opens the scratchpad.

## Building from source

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) or newer.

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
tests, the sample plugin and what the build generates from XAML. The badge at the top shows the
figure for `main`; the workflow *Pages* measures it with every change there.

### Project structure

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
| `tests/Meerkat.Tests` | Unit tests (xUnit) of the shell and the widgets |
| `tests/Meerkat.Views.Tests` | Tests of the views, on a screen that only exists in memory |
| `tests/Meerkat.Platform.Tests` | Tests of what is the same on every system |
| `tests/Meerkat.Platform.Windows.Tests`, `.Linux.Tests`, `.MacOS.Tests` | Tests against the real system, each run on its own |

### Test environment for the Docker widget

`deploy/wsl` contains a cloud-init configuration that provisions a dedicated WSL distribution with
Docker Engine and a few demo containers:

```powershell
./deploy/wsl/New-MeerkatWsl.ps1
```

Afterwards select the distribution `Meerkat` in the Docker widget settings. Remove it again with
`wsl --unregister Meerkat`.

### Demo data for the Git widget

Set the environment variable `MEERKAT_GIT_DEMO=1` before starting Meerkat to fill the Git widget with
made-up pipelines and reviews. No account and no network access are needed, which helps when working
on the layout or taking screenshots.

## Writing widgets

Every setup has something nobody else has: a backup that runs at night, a machine that has to be
woken, a deployment script of your own. Meerkat is built so that such a thing gets its place next
to the widgets it comes with.

Widgets implement a small interface. A widget of your own does not have to become part of Meerkat:
build it as a plugin against the package
[`DominiqueBoerner.Meerkat.Abstractions`](https://www.nuget.org/packages/DominiqueBoerner.Meerkat.Abstractions)
from nuget.org, copy the result into `%LocalAppData%\Meerkat\plugins\<name>`, and Meerkat loads it at its next start. The
*Plugins* page of the settings lists the plugins it found, switches them off, removes them, installs
what others listed and opens
that folder. A team that builds plugins for itself adds
[a list of its own](docs/building-widgets.md#a-list-of-your-own) there.

A template creates such a plugin, ready to be built and tried:

```powershell
dotnet new install DominiqueBoerner.Meerkat.Templates
dotnet new meerkat-plugin -n Acme.Deploys
```

Plugins run with all your rights, like any program you start. Only install those you trust.

[Build a widget for Meerkat](https://dominique-boerner.github.io/meerkat/plugins/) on the website
goes step by step from the template to a complete widget. [Building widgets](docs/building-widgets.md)
is the reference for both a plugin and a built-in widget.

## Releases

Releases are built by GitHub Actions. Pushing a tag of the form `v<major>.<minor>.<patch>` runs the
tests, publishes the setup and both archives for Windows, both archives for Linux, both disk images
for macOS, the packages for plugins and a list of what Meerkat is made of with SHA-256 checksums,
attests where the downloads come from and creates the GitHub release:

```powershell
git tag v1.0.0
git push origin v1.0.0
```

The setup is built from [build/installer/Meerkat.iss](build/installer/Meerkat.iss) with
[Inno Setup](https://jrsoftware.org/isinfo.php) 6.3 or later. `./build/Publish-Release.ps1` needs it
on your computer as well, unless you pass `-SkipInstaller`.

The disk images for macOS are signed and notarized by the release; [Signing for macOS](docs/signing-for-macos.md)
tells what that needs. [Signing updates](docs/signing-updates.md) does the same for the signature of
the checksums, which the updater verifies.

If the repository has a secret named `WINGET_TOKEN`, a release without a version suffix also opens
the pull request that brings it to winget as `DominiqueBoerner.Meerkat`. The token is a classic
GitHub token with the scope `public_repo`. The package has to exist in
[microsoft/winget-pkgs](https://github.com/microsoft/winget-pkgs) first, which takes one submission
by hand: `wingetcreate new <address of the setup>`.

Before tagging, move the entries under `Unreleased` in [CHANGELOG.md](CHANGELOG.md) to a section for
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

Tags with a suffix, such as `v1.0.0-beta.1`, are published as pre-releases. To produce the same
archives locally, run `./build/Publish-Release.ps1 -Version 1.0.0`.

## Contributing

Bug reports, ideas and pull requests are welcome. [CONTRIBUTING.md](CONTRIBUTING.md) tells how to
report something, what a change should come with, and when a widget is better off as a plugin.

## License

Meerkat is released under the [MIT License](LICENSE).
