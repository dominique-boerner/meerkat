# Acme.Plugin

A widget for [Meerkat](https://github.com/dominique-boerner/meerkat), loaded as a plugin.

## Building and trying it

It is built on Windows, with the .NET 10 SDK:

```powershell
dotnet build -t:InstallPlugin
```

This builds the plugin and copies it to `%LocalAppData%\Meerkat\plugins\Acme.Plugin`, where Meerkat
looks for plugins when it starts. Exit Meerkat before: a loaded plugin keeps its files open. Start
it afterwards, approve the plugin on the *General* page of the settings and restart Meerkat: the
widget is then in the status bar, the panel and the settings. Meerkat asks for this approval again
whenever a file of the plugin changed, so after every new build.

If it is not, the *General* page of the settings lists the plugins that were found, and says why
one does not work.

## Where to go on

- `StarterWidget.cs` is the widget: what it reports to the status bar, and when.
- `StarterView.xaml` is its page in the panel.
- [Building widgets](https://github.com/dominique-boerner/meerkat/blob/main/docs/building-widgets.md)
  describes everything a widget can do: alerts, actions for the action search, settings, hotkeys,
  secrets, and reaching other machines over SSH.

## Giving it to others

Whoever uses the plugin copies the output of `dotnet build --configuration Release` into a folder
named `Acme.Plugin` below `%LocalAppData%\Meerkat\plugins`. To install it for everybody who uses a
computer, the folder goes into `plugins` next to `Meerkat.exe` instead.

The plugin is built against a version of the contracts, named in `Acme.Plugin.csproj`. A Meerkat
that brings an older one refuses it, so raise that version only when the plugin needs what was added.
