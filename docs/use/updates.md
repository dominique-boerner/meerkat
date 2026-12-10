# Updates

On Windows, Meerkat keeps itself up to date and installs nothing without your consent. On Linux and macOS a new release is downloaded by hand.

Meerkat keeps itself up to date. At startup and once a day it asks the GitHub API for the releases of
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
plugin you install from that list, which is fetched from the address its entry names. Updating is only available in the
published single-file builds. Where `Meerkat.exe` lies in a folder only administrators may change,
such as `C:\Program Files`, Windows asks for administrator rights when the update is installed.
With those rights Meerkat checks the download once more by itself, and it looks for it in the profile
of the account that confirmed, so that has to be the account Meerkat runs under.

A Meerkat that was installed with the setup updates itself the same way, and then corrects the
version Windows lists under *Installed apps*. A package manager that reads the version from there
therefore sees what is installed, and running a newer setup over it works as well.
