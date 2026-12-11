# Documentation

Everything about Meerkat that does not fit on one page: how to install it, how to use it, what each
widget does, and how to build on it.

## Install

- [Windows](install/windows.md): the setup or an archive, and what the widgets need
- [Linux](install/linux.md): the archives, and what differs from Windows
- [macOS](install/macos.md): the disk image, and what differs from Windows
- [Verifying a download](install/verifying-a-download.md): checksums, where a file was built, what it is made of

## Use

- [The status bar and the panel](use/status-bar-and-panel.md): the hotkeys, cards, and everything the shell does
- [The action search](use/action-search.md): act on a hotkey, from wherever you are
- [Settings](use/settings.md): the pages of the settings, and the file behind them
- [Other machines](use/machines.md): enter a machine once, for all widgets
- [Updates](use/updates.md): how Meerkat keeps itself up to date
- [What Meerkat does with your access](use/privacy.md): what it contacts, and where secrets are kept

## Widgets

- [Docker](widgets/docker.md): containers here and on other machines, and the scan of their images
- [Git](widgets/git.md): pipelines and reviews of GitLab and GitHub
- [Server](widgets/server.md): Linux machines over SSH
- [Services](widgets/services.md): the status of the services your work depends on
- [Notes](widgets/notes.md): notes as Markdown files, and the scratchpad

## Plugins

A plugin adds a widget of its own, or adds to what is there, without the source of Meerkat.

- [Overview](plugins/README.md): what a plugin can add, and how it works
- [Build your first widget](plugins/first-widget.md): step by step from the template to a complete widget
- [The project of a plugin](plugins/project.md): the plugins folder, the project, versions and trust
- [Giving a plugin to others](plugins/publishing.md): a release, the registry, and a list of your own
- [When a plugin does not work](plugins/troubleshooting.md): what Meerkat says, and what to do
- [Moving a plugin to 2.0](plugins/moving-to-2.md): what a plugin built against 1.x has to change

## Plugin reference

- [The widget](plugins/widget.md): the interface, status and alerts, cards and hotkeys
- [Actions](plugins/actions.md): for the action search, and for a machine
- [Settings of a widget](plugins/settings.md): options Meerkat draws, and a section of your own
- [Services of the shell](plugins/services.md): what a constructor may ask for
- [Extending Meerkat](plugins/extending.md): a plugin without a widget, and the menu of a note
- [Reports](plugins/reports.md): what plugins read, and the actions they offer on it
- [Styling](plugins/styling.md): colours, fonts, control themes and icons
- [Storybook](https://dominique-boerner.github.io/meerkat/storybook/): what a page is built from, live in the browser in both looks, with the XAML
- [A widget built into Meerkat](plugins/built-in.md): a widget in this repository
- [Building widgets](building-widgets.md): where the parts of the former reference are now

## Contributing

How to report something and what a change should come with is told in
[CONTRIBUTING.md](../CONTRIBUTING.md).

- [Building from source](contributing/building.md): build, test, the projects, and data to try the widgets with
- [Releases](contributing/releasing.md): what a tag sets off, and what is done by hand
- [Signing updates](signing-updates.md): the signature the updater verifies
- [Signing for macOS](signing-for-macos.md): the certificate and the notarization of the disk images
- [Porting a view to Avalonia](porting-views.md): how the views were moved from WPF

## Writing these pages

These pages are Markdown files in the folder `docs` of the repository, and the
[website](https://dominique-boerner.github.io/meerkat/docs/) shows them as they are written there. A page begins with its title. This page lists every other one,
under the heading it belongs to; the website takes its order and its navigation from that list. Link
to another page by its file, such as `[Updates](use/updates.md)`, so that the link works here and on
the website. To check all links as CI does, and to build the pages of the website:

```powershell
dotnet run --project tools/Docs -- check docs
dotnet run --project tools/Docs -- build docs site/docs
```
