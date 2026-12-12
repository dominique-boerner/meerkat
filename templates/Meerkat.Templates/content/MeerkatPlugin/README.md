# Acme.Plugin

A widget for [Meerkat](https://github.com/dominique-boerner/meerkat), loaded as a plugin.

## Building and trying it

It is built with the .NET 10 SDK, on Windows, on Linux or on a Mac:

```powershell
dotnet build -t:InstallPlugin
```

This builds the plugin and copies it to `%LocalAppData%\Meerkat\plugins\Acme.Plugin`, on Linux to
`~/.local/share/Meerkat/plugins/Acme.Plugin`, on macOS to
`~/Library/Application Support/Meerkat/plugins/Acme.Plugin`, where Meerkat looks for plugins when it starts. Exit Meerkat before: a loaded plugin keeps its files open. Start
it afterwards, and the widget is in the status bar, the panel and the settings.

If it is not, the *Plugins* page of the settings lists the plugins that were found, and says why
one does not work.

## Where to go on

- `StarterWidget.cs` is the widget: what it reports to the status bar, and when.
- `StarterView.axaml` is its page in the panel.
- [The documentation for plugins](https://dominique-boerner.github.io/meerkat/docs/plugins/)
  describes everything a widget can do: alerts, actions for the action search, settings, hotkeys,
  secrets, and reaching other machines over SSH.
- `Acme.Plugin.xml` is what the plugin says about itself: its name, its author and what it does.
  Meerkat shows it in its settings. Put your name into it.
  Under `<Capabilities>` it also says what the plugin reaches for and what for, such as starting a
  program or using the network: Meerkat reads that from the code and shows your sentence beside it.
  [Saying what your plugin can do](https://dominique-boerner.github.io/meerkat/docs/plugins/publishing/#saying-what-your-plugin-can-do)
  lists what to name.

## Giving it to others

Whoever uses the plugin copies the output of `dotnet build --configuration Release` into a folder
named `Acme.Plugin` below `%LocalAppData%\Meerkat\plugins`, on Linux below
`~/.local/share/Meerkat/plugins`, on macOS below `~/Library/Application Support/Meerkat/plugins`. To install it for everybody who uses a
computer, the folder goes into `plugins` next to the program of Meerkat instead.

On GitHub, `.github/workflows/release.yml` does the packing: push a tag that names the version of
`Acme.Plugin.csproj`, such as `v1.0.0`, and it publishes a release with `Acme.Plugin.zip`. The
release also says what an entry in the
[registry of Meerkat](https://dominique-boerner.github.io/meerkat/docs/plugins/publishing/#getting-listed)
has to name, so that Meerkat can install the plugin from its settings. Started by hand, the workflow
builds and packs without publishing.

The plugin is built against a version of the contracts, named in `Acme.Plugin.csproj`. A Meerkat
that brings an older one refuses it, so raise that version only when the plugin needs what was added.
