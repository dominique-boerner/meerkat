# Updates

Meerkat looks for new versions on Windows, Linux and macOS, and installs them itself, with your consent. Where it cannot, it downloads the new release and you put it in place.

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
plugin you install from that list, which is fetched from the address its entry names. Once you
switch on that [plugins are kept up to date](#plugins), it asks for that list by itself as well. Where `Meerkat.exe` lies in a folder only administrators may change,
such as `C:\Program Files`, Windows asks for administrator rights when the update is installed.
With those rights Meerkat checks the download once more by itself, and it looks for it in the profile
of the account that confirmed, so that has to be the account Meerkat runs under.

A Meerkat that was installed with the setup updates itself the same way, and then corrects the
version Windows lists under *Installed apps*. A package manager that reads the version from there
therefore sees what is installed, and running a newer setup over it works as well.

## On macOS

A Meerkat that was installed from the disk image of a release updates itself as on Windows: it
downloads the disk image for your processor, verifies it against the published checksum and its
signature, and offers *Restart and install* and *Install on exit*. To install, it opens the disk
image, checks the app in it, puts it in place of the one that runs and starts it. The app is only
taken when its signature is valid and from the same Developer ID team as the one that runs, so the
keychain goes on handing Meerkat its secrets without asking.

Where Meerkat cannot do that, it hands the disk image to you as described [below](#where-meerkat-hands-the-download-over):
when the app lies in a folder you may not write to, as *Applications* is for an account that is no
administrator, and when installing fails. The card in the panel and the *About* page then say what
went wrong. Meerkat does not ask for the password of an administrator.

## On Linux

A Meerkat that was unpacked from the archive of a release, into a folder you may write to, updates
itself as on Windows: it downloads the archive that fits your copy, with or without the runtime,
verifies it against the published checksum and its signature, and offers *Restart and install*
and *Install on exit*. To install, it takes the program `Meerkat` out of the archive, puts it in
place of the one that runs and starts it. `LICENSE` and `README.md` are replaced as well where
they lie beside the program. The entry of *Start when you sign in* names the same path and stays
as it is.

Where Meerkat cannot do that, it hands the archive to you as described [below](#where-meerkat-hands-the-download-over):
when the program lies in a folder you may not write to, as `/opt` or `/usr/local/bin`, and when
installing fails. Meerkat does not ask for `sudo`. A Meerkat that a package manager installed is
updated by that package manager.

## Where Meerkat hands the download over

On Linux and macOS in the cases above, Meerkat looks for a new version the same way, at
startup and once a day, and shows the same hint,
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

## Plugins

A plugin you installed from a list is not updated by itself unless you say so. The page *Plugins*
of the settings offers *Update* at a plugin once its list names a later version, and reads the list
when you press the button there.

*Keep plugins up to date* on that page changes that. It is off in a new installation, and while it
is off Meerkat asks no list unless you press a button. Switched on, Meerkat reads the list at
startup and once a day, as it looks for its own updates, and only while a plugin from that list is
installed. For each of those plugins:

- A later version that fits your system and **can do no more** than the one you have is fetched,
  checked against the SHA-256 its entry names, and moves in when Meerkat starts the next time.
  Meerkat does not restart for it and replaces nothing while it runs. Until that start, the page
  *Plugins* says that it waits, and *Undo* takes it back. While the switch is on, the next look
  fetches it again: to stay with a version, switch it off.
- A later version that **can do more**, or whose code Meerkat could not read, is not put in place.
  The page *Plugins* says that it waits for you, and *Update* asks about it as
  [any update that can do more](privacy.md) does.
- What goes wrong, a list or a download that cannot be fetched or a file that is not the one its
  entry names, changes nothing. It is written to the error log and tried again the next day.

With the switch on, a version that can do no more than the one you have moves in **without
anybody looking at it** on your side. For the list of Meerkat, the review of the pull request that
changed its entry stands in for that look. For a list you added, nothing does: nobody at Meerkat
sees what it offers. That is why such a list takes part only where you switch it on in its row,
under the lists the page *Plugins* names beside *Available*. Its access token, where it signs in,
is then sent to its host without a button being pressed.

Meerkat keeps up to date only what it installed from a list itself, and follows a plugin only in
the list it was installed from. A plugin you copied into the plugins folder by hand is left alone,
and so is one whose assembly was replaced after it was installed: it may be a build you work on. A
plugin that was installed before Meerkat kept note of the list counts as copied by hand until you
press *Update* for it once.

## A copy that is no download of a release

A Meerkat that was built from the source does not look for new versions, and the *About* page says
so. That is a copy that runs from its build folder with `Meerkat.dll` beside the program, on macOS
one that runs outside an app, and on Linux an AppImage. An app for macOS that you built yourself
is signed ad hoc and not by the author: it is told about a new release and handed its disk image,
and does not replace itself. It is updated the way it got there, such as
by fetching the source again and building it.
