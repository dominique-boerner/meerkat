# Install on Windows

Meerkat runs on Windows 10 and 11, x64. The setup installs it for you alone and does not ask for administrator rights.

## With the setup

1. Download `Meerkat-<version>-win-x64-setup.exe` from the
   [latest release](https://github.com/dominique-boerner/meerkat/releases/latest) and run it.
2. Press `Ctrl+Alt+M` for the panel and `Ctrl+Alt+A` to search actions.

The setup bundles the runtime, installs into your own profile, adds Meerkat to the Start menu and to
*Installed apps*, from where it can be removed again. Removing it leaves your settings in place.

Windows asks before it runs the setup, because the downloads for Windows are not signed with a code
signing certificate yet; [Verifying a download](verifying-a-download.md) tells how to check the file instead.

## From an archive

There are archives as well, for those who prefer to extract Meerkat anywhere and run `Meerkat.exe`
from there:

- `Meerkat-<version>-win-x64.zip` requires the
  [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0)
- `Meerkat-<version>-win-x64-self-contained.zip` bundles the runtime

## After the first start

Meerkat shows its status bar in the top right corner, from where you can move it anywhere, and adds
an icon to the notification area. To have Meerkat start with Windows, switch that on in the settings
under *General*.

## What you need

| | |
|---|---|
| Operating system | Windows 10 or 11, x64 |
| Runtime | Only for the archive without `-self-contained`: the [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) |
| [Docker widget](../widgets/docker.md) | WSL 2 with Docker Engine installed **inside** a distribution. Docker Desktop is not required. |
| [Git widget](../widgets/git.md) | A personal access token for GitLab or GitHub |
| [Server widget](../widgets/server.md) and [other machines](../use/machines.md) | The OpenSSH client that ships with Windows (`ssh.exe`) |
