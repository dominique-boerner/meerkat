# Install on Linux

Meerkat runs on Linux, x64, from the same source as on Windows. A release has two archives for it.

## From an archive

- `Meerkat-<version>-linux-x64.tar.gz` requires the
  [.NET 10 Runtime](https://dotnet.microsoft.com/download/dotnet/10.0)
- `Meerkat-<version>-linux-x64-self-contained.tar.gz` bundles the runtime

Extract one and start the program in its folder:

```sh
tar -xzf Meerkat-<version>-linux-x64-self-contained.tar.gz
Meerkat-<version>-linux-x64-self-contained/Meerkat
```

CI builds and starts Meerkat both ways on Ubuntu, on a screen that only exists in memory. On a real
desktop it is tried less than on Windows; [say](https://github.com/dominique-boerner/meerkat/issues/new/choose)
what does not work there.

## What differs from Windows

- **Docker** is the one of the computer itself, without WSL. Your user must be allowed to use it
  without `sudo`.
- **Secrets** such as access tokens are kept in your keyring (GNOME Keyring, KWallet) through
  `secret-tool` of libsecret. On Ubuntu that is the package `libsecret-tools`.
- **Settings** and the error log are in `~/.config/Meerkat`, **plugins** in
  `~/.local/share/Meerkat/plugins`.
- **Updates** are installed by a Meerkat from an archive of a release itself, with your consent, see
  [Updates](../use/updates.md). Where it may not write to its folder, it puts the archive of the
  new release into your folder for downloads. A Meerkat you built from the source is updated by
  fetching the source again and building it.
- **Shortcuts** are asked of the desktop. Where it grants none, bind keys of the desktop to what a
  running Meerkat can be told: `Meerkat toggle` opens or closes the panel, `Meerkat search` opens the
  action search. The entry in the start menu offers these as actions.
- **Starting when you sign in**, a setting under *General*, writes an entry to `~/.config/autostart`.
- **Hiding Meerkat from screen sharing** is not available: neither X11 nor Wayland lets a window
  ask to be left out of what is captured.
