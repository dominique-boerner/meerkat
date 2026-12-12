# The project of a plugin

A plugin is a folder that holds an assembly of the same name. This page says where that folder is, what the project looks like, and which plugin a Meerkat loads.

## The plugins folder

A plugin is a folder that holds an assembly of the same name:

```
%LocalAppData%\Meerkat\plugins\
  Acme.Deploys\
    Acme.Deploys.dll      every public class in it that implements IOverlayWidget becomes a widget
    Some.Library.dll      whatever else the plugin needs
```

On Linux that folder is `~/.local/share/Meerkat/plugins`, on macOS
`~/Library/Application Support/Meerkat/plugins`. Meerkat looks into it when it starts, and
into a `plugins` folder next to its program, `Meerkat.exe` on Windows,
where an administrator can install plugins for everybody who uses the computer. Updates of Meerkat
leave both alone. *Open plugins folder* on the *Plugins* page of the settings leads there; the page
also lists the plugins that were found, and says why if one does not work.

The parts below describe one thing each. [From the template to the list](publishing.md#from-the-template-to-the-list)
is the way through all of them, from an empty folder to a plugin Meerkat installs from its settings.

## Starting from the template

A template for `dotnet new` creates the project with a first widget and its page:

```powershell
dotnet new install DominiqueBoerner.Meerkat.Templates
dotnet new meerkat-plugin -n Acme.Deploys
```

The first line is needed once; `dotnet new update` brings a newer template later. The name decides
what everything is called:

| From `-n Acme.Deploys` | |
|---|---|
| `Acme.Deploys` | The folder, the project, the assembly and the namespace |
| `DeploysWidget`, `DeploysView` | The widget and its page, after the part behind the last dot |
| `acme-deploys` | The id of the widget; settle it before anybody uses the plugin |

Then build it and copy it to where Meerkat looks for plugins, in one step:

```powershell
cd Acme.Deploys
dotnet build -t:InstallPlugin
```

Exit Meerkat before, as a loaded plugin keeps its files open, and start it afterwards. The widget
shows when it last looked for something; replace `Refresh` in `DeploysWidget.cs` with what yours
watches. The rest of this document applies from [Status and alerts](widget.md#status-and-alerts) on.

The project also brings a `README.md` for those who will use the plugin, and an `AGENTS.md` that
tells a coding assistant the rules a widget follows.

## The project

The template writes the project described here; this is what it consists of, and how to set one up
by hand. The contracts are published as packages on nuget.org:
[`DominiqueBoerner.Meerkat.Abstractions`](https://www.nuget.org/packages/DominiqueBoerner.Meerkat.Abstractions),
and [`DominiqueBoerner.Meerkat.Ssh`](https://www.nuget.org/packages/DominiqueBoerner.Meerkat.Ssh)
for widgets that reach other machines. The assemblies in them are named `Meerkat.Abstractions` and
`Meerkat.Ssh`, as are the namespaces. A package reference is all a project needs:

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <!-- Copies the libraries the plugin uses next to it, where Meerkat looks for them. -->
    <EnableDynamicLoading>true</EnableDynamicLoading>
  </PropertyGroup>
  <ItemGroup>
    <!-- Meerkat brings the contracts itself, so they are built against but not copied. -->
    <PackageReference Include="DominiqueBoerner.Meerkat.Abstractions" Version="2.6.0" ExcludeAssets="runtime" />
  </ItemGroup>
</Project>
```

Where nuget.org cannot be reached, the same packages are attached to every
[release](https://github.com/dominique-boerner/meerkat/releases); download them into a folder and
name it as a package source in a `nuget.config` next to the project.

Name the assembly like the folder it will be installed into. There is nothing to register: the
widget from step 2 works as it is. Its constructor may ask for the
[services provided by the shell](services.md), and for `ISshClient` and
`MachineRegistry` when the project references `Meerkat.Ssh`. Build the project, copy the output into
a folder below the plugins folder, and restart Meerkat.

A test project that references the plugin gets the contracts without their libraries too, as
`ExcludeAssets="runtime"` goes along with the reference, and its tests then fail to load
`Meerkat.Abstractions`. Reference the package once more in the test project, without
`ExcludeAssets`: no Meerkat brings the contracts there.

`samples/Meerkat.Plugins.Sample` is such a plugin, with a page written in XAML (`DiskView.axaml`). It references the
project instead of the package only because it lives in this repository.

## What is shared and what is not

- Whatever Meerkat brings itself is shared with the plugin: the contracts, Avalonia, and the libraries
  Meerkat uses. A copy of one of them in the plugin's folder is ignored.
- Everything else is loaded from the plugin's folder and belongs to that plugin alone, so two plugins
  may bring different versions of the same library.
- The id of a widget must not be taken by another widget; prefix it with something of your own, such
  as `acme-deploys`.
- A loaded plugin keeps its files open. To replace one, exit Meerkat first.

## Versions

The packages carry the version of the contract, not of Meerkat, and it only moves when the contract
does. Meerkat loads a plugin built against the same major version and a minor version up to its own:

| Built against | Meerkat brings | |
|---|---|---|
| 2.0 | 2.5 | Loaded: a minor version only adds |
| 2.6 | 2.5 | Refused: the plugin may use what this Meerkat lacks; update Meerkat |
| 1.x | 2.0 | Refused: something a plugin may use changed; rebuild the plugin against 2.0, see [Moving a plugin to 2.0](moving-to-2.md) |

## Trust

A plugin is code that runs as part of Meerkat with all rights of the user: it can read files, reach
the network and read what other widgets stored in the keyring of the system. Meerkat only loads what
lies in the two folders. It fetches a plugin only when you press *Install* on the page *Plugins*,
or, once you switched on *Keep plugins up to date* there, a later version of one you installed
that can do no more than the one you have,
and installs what it fetched only if it is the file the registry names by its SHA-256: that says
the file is the one its author listed, not that anybody reviewed it. Install only plugins whose
source you
trust.

What a widget shares through [reports](reports.md) is what it means plugins to read, and what a plugin
that plays by the rules gets. It is no wall: a plugin runs with all rights of the user and could look
for the same data on its own, which is why there is no switch that pretends otherwise.

A plugin without a widget has no switch of its own. The settings list under *Plugins* what every
plugin added. The switch in its row there keeps Meerkat from loading it, and *Remove …* deletes
its folder; both happen when Meerkat starts the next time, as a loaded plugin keeps its files open.
For a plugin that added a widget, *Remove plugin …* is at the foot of the settings page of that
widget, next to its repository and its folder.
