# Updates

Meerkat looks for new versions on Windows, Linux and macOS. On Windows it installs them itself, with your consent; on Linux and macOS it downloads the new release and you put it in place.

On Windows, Meerkat keeps itself up to date. At startup and once a day it asks the GitHub API for the releases of
this repository, downloads a newer version in the background and verifies it against the published
SHA-256 checksum. A version that carries a [signing key](../signing-updates.md) also requires that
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
plugin you install from that list, which is fetched from the address its entry names. Where `Meerkat.exe` lies in a folder only administrators may change,
such as `C:\Program Files`, Windows asks for administrator rights when the update is installed.
With those rights Meerkat checks the download once more by itself, and it looks for it in the profile
of the account that confirmed, so that has to be the account Meerkat runs under.

A Meerkat that was installed with the setup updates itself the same way, and then corrects the
version Windows lists under *Installed apps*. A package manager that reads the version from there
therefore sees what is installed, and running a newer setup over it works as well.

## On Linux and macOS

Meerkat looks for a new version the same way, at startup and once a day, and shows the same hint,
the same dot and the release notes. It does not put the new version in place itself. It downloads
the file of the release that fits your copy, verifies it against the published checksum and its
signature as on Windows, and puts it into your folder for downloads:

- On Linux the archive, `Meerkat-<version>-linux-x64.tar.gz` or the one that brings its runtime,
  whichever you run. The folder is the one your desktop names for downloads, `~/Downloads` where it
  names none.
- On macOS the disk image for your processor, `Meerkat-<version>-osx-arm64.dmg` or
  `Meerkat-<version>-osx-x64.dmg`, in `~/Downloads`.

The card in the panel and the *About* page then offer *Show the download* in place of *Restart and
install*: on macOS it opens the disk image, on Linux it shows the archive in your file manager.
Quit Meerkat and put the new one in place of the old one, as the line beside the button says.
Installing when Meerkat exits is not offered there.

## A copy that is no download of a release

A Meerkat that was built from the source does not look for new versions, and the *About* page says
so. That is a copy that runs from its build folder with `Meerkat.dll` beside the program, on macOS
one that runs outside an app, and on Linux an AppImage. It is updated the way it got there, such as
by fetching the source again and building it.
