# Install on macOS

Meerkat runs on macOS 14 or later, which is what .NET 10 supports, on Apple silicon and on Intel. A release has a disk image for each.

## From the disk image

- `Meerkat-<version>-osx-arm64.dmg` for a Mac with Apple silicon
- `Meerkat-<version>-osx-x64.dmg` for a Mac with an Intel processor

Open the one for your Mac and drag Meerkat into *Applications*. The app brings the .NET runtime
along and needs nothing installed to run. It is signed with the Developer ID certificate of the
author and notarized by Apple, so macOS opens it as it opens any app that was downloaded: it asks
once whether to open it, and names who it is from.

The releases up to 2.7.0 have no disk images. It was tried on one Mac with Apple silicon, and the build for Intel on the same Mac under Rosetta.

## What differs from Windows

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
  certificate of yours, see [Building from source](../contributing/building.md#on-macos).
- **Settings** are in `~/Library/Application Support/Meerkat`, **plugins** in
  `~/Library/Application Support/Meerkat/plugins`, the error log in `~/Library/Logs/Meerkat`.
- **Notes** that are deleted go to the trash of the Finder, which can put them back.
- **A terminal on a server** opens in Terminal, or in the app you open `.command` files with.
- **Updates** are installed by Meerkat itself, with your consent, see [Updates](../use/updates.md).
  Where it cannot, as for an account that may not write to *Applications*, it puts the disk image
  of the new release into *Downloads*: quit Meerkat and drag the new one into *Applications*, over
  the one that is there.
- **Starting when you sign in**, a setting under *General*, writes a launch agent to
  `~/Library/LaunchAgents`; System Settings lists it under *General → Login Items*.
- **Notifications** are those of macOS, and only come from Meerkat.app, not from a build started with
  `dotnet run`. The first one makes macOS ask whether Meerkat may show any; without that the status
  bar can be switched off, but nothing tells what broke. System Settings → *Notifications* →
  *Meerkat* is where that is changed.
- **Hiding Meerkat from screen sharing** is not offered: since macOS 15, screen sharing and recordings
  through ScreenCaptureKit show the windows of an app even where it asks to be left out.
- **Animations** follow *Reduce motion* under *Accessibility → Display*.
