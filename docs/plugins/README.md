# Plugins

Every setup has something nobody else has: a backup that runs at night, a machine that has to be
woken, a deployment of your own. Meerkat is built to be built on. A plugin gives such a thing its
place next to what Meerkat comes with, from a repository of yours and without the source of Meerkat.

## What a plugin can add

| A plugin adds | The user meets it | Read |
|---|---|---|
| A widget | As a chip in the status bar, cards when something breaks, a page in the panel, a page in the settings, actions in the action search and hotkeys | [Build your first widget](first-widget.md), [The widget](widget.md) |
| Actions for a machine | In the menu of every machine they entered, wherever a widget shows it: wake it, flush a cache | [Actions for a machine](actions.md#actions-for-a-machine) |
| Actions on what a widget reports | Where the widget shows the report, such as *Why did it fail?* in the menu of a failed pipeline | [Actions on reports](reports.md#actions-on-reports) |
| Entries in the menu of a note | Behind a right click on a note in the Notes widget | [The menu of a note](extending.md#the-menu-of-a-note) |
| Reports of its own | Not at all: they are what other plugins read and act on | [Offering reports](reports.md#offering-reports) |

A plugin may hold widgets, additions to what is there, or both. Whatever it adds, Meerkat names the
plugin next to it and lists it on the page *Plugins* of the settings.

## How a plugin works

- **It is a folder with an assembly of the same name.** Meerkat looks into its plugins folder when
  it starts and loads what it finds. There is nothing to register. See
  [The project of a plugin](project.md).
- **It is built against a package**, `DominiqueBoerner.Meerkat.Abstractions` from nuget.org, which
  holds the contracts and the theme of the shell. The package has a version of its own, and Meerkat
  loads a plugin built against the same major version and a minor version up to its own. See
  [Versions](project.md#versions).
- **It is the same on Windows, Linux and macOS**, unless it calls one of them directly.
- **It runs with the rights of the user.** There is no sandbox: a plugin can do what any program
  the user starts can do, and Meerkat says so before it installs one. See [Trust](project.md#trust).
- **A plugin that fails does not take Meerkat down.** The shell suspends a widget that throws, says
  so in the status bar and offers to start it again.

## Start

A template creates a plugin that builds and loads, with a first widget:

```powershell
dotnet new install DominiqueBoerner.Meerkat.Templates
dotnet new meerkat-plugin -n Acme.Deploys
cd Acme.Deploys
dotnet build -t:InstallPlugin
```

[Build your first widget](first-widget.md) goes on from there, step by step, to a widget that
watches something real, with a status, alerts, a page, settings and an action. The repository has
three plugins to read: [a widget](../../samples/Meerkat.Plugins.Sample),
[an action on what the Git widget reports](../../samples/Meerkat.Plugins.LogHints) and
[actions for a machine](../../samples/Meerkat.Plugins.MachineDemo).

## Give it to others

The project from the template publishes a release on GitHub when a tag is pushed. With an entry in
the [registry](../../registry) of Meerkat, the plugin is listed in the settings of everybody and
installed with one click; a team keeps a list of its own, also behind a sign-in. See
[Giving a plugin to others](publishing.md).

## When something is missing

If a plugin does not load, [When a plugin does not work](troubleshooting.md) lists what Meerkat says
and what to do. If the contracts lack what your plugin needs, or do not do what they say,
[say so](https://github.com/dominique-boerner/meerkat/issues/new/choose) with the form *Building a
plugin*.
