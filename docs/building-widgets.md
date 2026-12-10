# Building widgets

A widget is a class that implements `IOverlayWidget` from `Meerkat.Abstractions`. It contributes two
things to the shell:

- a **status** and **alerts** for the status bar, which is all the user sees while everything works
- a **page** in the panel, where the user looks at details and acts on them

The shell draws the status bar and the panel, decides what is prominent enough to show, and isolates
failures.

This document is the reference. To build a first plugin step by step, from `dotnet new` to a widget
with a status, alerts, a page, settings and an action, follow the guide on the website:
[Build a widget for Meerkat](https://dominique-boerner.github.io/meerkat/plugins/).

A widget reaches Meerkat in one of two ways, and is written the same for both:

- as a **plugin**: a project of your own, in a repository of your own, whose build output is copied
  into the plugins folder of an unchanged Meerkat. This is the way for a widget that is of use to
  you or your company only. `dotnet new meerkat-plugin` creates one; see
  [Shipping a widget as a plugin](#shipping-a-widget-as-a-plugin).
- **built in**: a project in this repository that is compiled into the application. This is the way
  for a widget that is meant to become part of Meerkat. Steps 1 to 3 describe it.

## 1. Create a project

Add a class library next to the existing widgets and reference the abstractions:

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <ItemGroup>
    <ProjectReference Include="..\Meerkat.Abstractions\Meerkat.Abstractions.csproj" />
  </ItemGroup>
</Project>
```

The target framework and code analysis settings are inherited from `Directory.Build.props`.

## 2. Implement `IOverlayWidget`

This widget watches the free space of the home directory. It reports a status for the status bar, raises an alert
when space runs low, and shows a line of text as its page.

```csharp
using System.IO;
using Avalonia.Controls;
using Avalonia.Threading;
using Meerkat.Abstractions;

public sealed class DiskWidget(IOverlayState overlayState) : IOverlayWidget
{
    private const double WarningThresholdGigabytes = 20;

    private DispatcherTimer? _timer;
    private TextBlock? _view;
    private DateTimeOffset? _lowSince;

    public event EventHandler? StatusChanged;

    public string Id => "disk";

    public string Title => "Disk";

    public string Icon => "";

    public Control View => _view ??= new TextBlock();

    public WidgetStatus? Status { get; private set; }

    public IReadOnlyList<WidgetAlert> Alerts { get; private set; } = [];

    public Task StartAsync(CancellationToken cancellationToken)
    {
        // Made here: the timer belongs to the UI thread, which starts the widget.
        _timer ??= new DispatcherTimer(TimeSpan.FromSeconds(30), DispatcherPriority.Background, OnTick);
        _timer.Start();
        Refresh();
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        _timer?.Stop();
        return Task.CompletedTask;
    }

    private void OnTick(object? sender, EventArgs e)
    {
        // Skip work nobody can see.
        if (overlayState.IsVisible)
        {
            Refresh();
        }
    }

    private void Refresh()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var freeGigabytes = new DriveInfo(home).AvailableFreeSpace / 1e9;
        var isLow = freeGigabytes < WarningThresholdGigabytes;
        _lowSince = isLow ? _lowSince ?? DateTimeOffset.Now : null;

        Status = new WidgetStatus("Disk", $"{freeGigabytes:0} GB", isLow ? WidgetSeverity.Warning : WidgetSeverity.Ok);
        Alerts = isLow
            ? [new WidgetAlert(WidgetSeverity.Warning, "The home directory is almost full", $"{freeGigabytes:0} GB free", _lowSince!.Value)]
            : [];
        if (_view is not null)
        {
            _view.Text = $"{freeGigabytes:0.0} GB free";
        }

        StatusChanged?.Invoke(this, EventArgs.Empty);
    }
}
```

| Member | Purpose |
|---|---|
| `Id` | Stable identifier. Used as the key for the stored settings, so do not change it after release. |
| `Title` | Shown in the settings, and on the tab of the widget in the panel. A widget that reports a `Status` has its chips of the status bar as its tab instead. |
| `Icon` | A glyph of the icon font of the theme, by its code point in Segoe Fluent Icons; shown on the cards of the widget, in the action search and in the settings. See [Icons](#icons). |
| `View` | The widget's page in the panel. Created lazily on the UI thread; return the same instance on every call. |
| `HeaderView` | Optional content above the page, for example a summary and buttons. |
| `Status` | The widget's chip in the status bar: a label, a compact figure and a severity. Return null while there is nothing to report. |
| `AdditionalStatuses` | Further chips, shown right after `Status`. For the rare widget that watches two things worth telling apart at a glance, as the Docker widget does with containers and images. |
| `Alerts` | Conditions that need attention right now. An alert may bring an `Icon` that tells what it is about; otherwise its card shows the icon of the widget. Keep the title stable while the alert says the same thing: a card the user put away returns when the title changes. An action whose targets are not found by their title alone, such as notes by their text, finds further ones for what the user typed in `FindTargets`. An alert may also name one of the `Actions` of the widget in its `Action`, with the word for the button and, where the action asks for one, the target; its card then offers to run it, the way the action search would. |
| `MinimumPanelWidth` | How wide the panel needs to be while the page of the widget is shown, in device-independent pixels, such as for a page with a wide table. Null (the default) asks for nothing. The panel is as wide as the user set it or as the page needs, whichever is more, follows the tab that is shown and stays within the screen. The width is read when the tab is chosen and when the panel is placed, so a page that changes while it is shown (a list, then a detail view) cannot ask for another width in between. While such a page is shown, dragging the corner of the panel changes the width the user set only once it is dragged beyond what the page needs. Contracts 2.4. |
| `StatusCard` | Optional card below the status bar for something the user chose to keep in view, see [Status cards and hotkeys](#status-cards-and-hotkeys). |
| `Hotkeys` | Optional global hotkeys, see [Status cards and hotkeys](#status-cards-and-hotkeys). |
| `Actions` | Optional things the widget does on request, see [Actions](#actions). |
| `GetMachineActions` | Obsolete: add a `MachineAction` through `IMeerkatApp` instead, see [Actions for a machine](#actions-for-a-machine). |
| `ReportsDescription`, `Reports` | Optional: what the widget lets plugins read and act on, see [Reports](#reports). |
| `StatusChanged` | Raise it whenever `Status`, `AdditionalStatuses`, `Alerts`, `StatusCard` or what `GetMachineActions` answers changed. It may be raised from any thread. |
| `Settings` | Optional: what can be set about the widget, as options Meerkat draws the page from, see [Settings](#settings). |
| `SettingsPage` | Optional settings page the widget draws all by itself; not asked for where `Settings` is there. |
| `StartAsync` / `StopAsync` | Called when the widget is enabled, disabled or restarted, and on shutdown. Both run on the UI thread. |

## 3. Register the widget

Expose an extension method from your project and call it in `App.ConfigureServices` of `Meerkat.App`:

```csharp
public static class DiskWidgetServiceCollectionExtensions
{
    public static IServiceCollection AddDiskWidget(this IServiceCollection services) =>
        services.AddSingleton<IOverlayWidget, DiskWidget>();
}
```

```csharp
services.AddDockerWidget();
services.AddGitWidget();
services.AddDiskWidget();
```

Add a project reference from `Meerkat.App` to the widget project and the widget appears in the status
bar, the panel and the settings.

## Shipping a widget as a plugin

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

The parts below describe one thing each. [From the template to the list](#from-the-template-to-the-list)
is the way through all of them, from an empty folder to a plugin Meerkat installs from its settings.

### Starting from the template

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
watches. The rest of this document applies from [Status and alerts](#status-and-alerts) on.

The project also brings a `README.md` for those who will use the plugin, and an `AGENTS.md` that
tells a coding assistant the rules a widget follows.

### The project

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
    <PackageReference Include="DominiqueBoerner.Meerkat.Abstractions" Version="2.4.0" ExcludeAssets="runtime" />
  </ItemGroup>
</Project>
```

Where nuget.org cannot be reached, the same packages are attached to every
[release](https://github.com/dominique-boerner/meerkat/releases); download them into a folder and
name it as a package source in a `nuget.config` next to the project.

Name the assembly like the folder it will be installed into. There is nothing to register: the
widget from step 2 works as it is. Its constructor may ask for the
[services provided by the shell](#services-provided-by-the-shell), and for `ISshClient` and
`MachineRegistry` when the project references `Meerkat.Ssh`. Build the project, copy the output into
a folder below the plugins folder, and restart Meerkat.

A test project that references the plugin gets the contracts without their libraries too, as
`ExcludeAssets="runtime"` goes along with the reference, and its tests then fail to load
`Meerkat.Abstractions`. Reference the package once more in the test project, without
`ExcludeAssets`: no Meerkat brings the contracts there.

`samples/Meerkat.Plugins.Sample` is such a plugin, with a page written in XAML (`DiskView.axaml`). It references the
project instead of the package only because it lives in this repository.

### What is shared and what is not

- Whatever Meerkat brings itself is shared with the plugin: the contracts, Avalonia, and the libraries
  Meerkat uses. A copy of one of them in the plugin's folder is ignored.
- Everything else is loaded from the plugin's folder and belongs to that plugin alone, so two plugins
  may bring different versions of the same library.
- The id of a widget must not be taken by another widget; prefix it with something of your own, such
  as `acme-deploys`.
- A loaded plugin keeps its files open. To replace one, exit Meerkat first.

### Versions

The packages carry the version of the contract, not of Meerkat, and it only moves when the contract
does. Meerkat loads a plugin built against the same major version and a minor version up to its own:

| Built against | Meerkat brings | |
|---|---|---|
| 2.0 | 2.4 | Loaded: a minor version only adds |
| 2.5 | 2.4 | Refused: the plugin may use what this Meerkat lacks; update Meerkat |
| 1.x | 2.0 | Refused: something a plugin may use changed; rebuild the plugin against 2.0, see [Moving a plugin to 2.0](moving-plugins-to-2.md) |

### Trust

A plugin is code that runs as part of Meerkat with all rights of the user: it can read files, reach
the network and read what other widgets stored in the keyring of the system. Meerkat only loads what
lies in the two folders. It fetches a plugin only when you press *Install* on the page *Plugins*,
and installs what it fetched only if it is the file the registry names by its SHA-256: that says
the file is the one its author listed, not that anybody reviewed it. Install only plugins whose
source you
trust.

What a widget shares through [reports](#reports) is what it means plugins to read, and what a plugin
that plays by the rules gets. It is no wall: a plugin runs with all rights of the user and could look
for the same data on its own, which is why there is no switch that pretends otherwise.

A plugin without a widget has no switch of its own. The settings list under *Plugins* what every
plugin added. The switch in its row there keeps Meerkat from loading it, and *Remove …* deletes
its folder; both happen when Meerkat starts the next time, as a loaded plugin keeps its files open.
For a plugin that added a widget, *Remove plugin …* is at the foot of the settings page of that
widget, next to its repository and its folder.

### What a plugin says about itself

Meerkat knows a plugin by the name of its folder. A plugin that brings a file `<Id>.xml` next to
its assembly is also known by a name, its author and what it does:

```xml
<?xml version="1.0" encoding="utf-8"?>
<Plugin xmlns="https://dominique-boerner.github.io/meerkat/registry/1">
  <Id>Acme.Deploys</Id>
  <Name>Deploys</Name>
  <Author>Acme</Author>
  <Description>Says which version runs on which of your servers, and since when.</Description>
</Plugin>
```

The `Id` is the name of the assembly and of the folder; a file that names another is not used.
`Repository`, `Platforms` and `Contracts` may be added, as [below](#getting-listed): the file is
the entry of the registry, so a plugin that gets listed hands in the file it already has. Meerkat
reads it from the folder and asks nobody, so it serves a plugin that is never listed just as
well. The page *Plugins* of the settings shows a plugin by what the file says; one without the
file is shown by the name of its folder and works as before.

The template brings the file and copies it next to the assembly:

```xml
<None Update="Acme.Deploys.xml" CopyToOutputDirectory="PreserveNewest" />
```

### Getting listed

The repository of Meerkat keeps a registry of plugins: a list of what others built, with a link to
each. To have a plugin of yours on it, open a pull request that adds one file, the one the plugin
[says about itself](#what-a-plugin-says-about-itself) with three more lines,
`registry/plugins/<Id>.xml`:

```xml
<?xml version="1.0" encoding="utf-8"?>
<Plugin xmlns="https://dominique-boerner.github.io/meerkat/registry/1">
  <Id>Acme.Deploys</Id>
  <Name>Deploys</Name>
  <Author>Acme</Author>
  <Description>Says which version runs on which of your servers, and since when.</Description>
  <Repository>https://github.com/acme/meerkat-deploys</Repository>
  <Platforms>
    <Platform>windows</Platform>
    <Platform>linux</Platform>
  </Platforms>
  <Contracts>2</Contracts>
</Plugin>
```

| | |
|---|---|
| `Id` | The name of the assembly, and so of the folder the plugin is installed into. The file is named like it. No other entry may have it, in whatever case. |
| `Name`, `Author` | What the plugin is called and who wrote it, a line of up to 60 characters each. |
| `Description` | One or two sentences on what it is for, up to 240 characters on one line. |
| `Repository` | Where its source and its README are, as an `https` address. |
| `Platforms` | Where you ran it and it works: `windows`, `linux`, `macos`, or several of them. |
| `Contracts` | The major version of the contracts it is built against. |
| `Version` | Optional: the version that is offered, as the assembly states it, such as `1.4.0`. |
| `Download` | Optional: what to fetch to install the plugin, see below. |

A plugin is expected to run on Windows, on Linux and on macOS, as Meerkat does. Name one of them only if the
plugin is about something the other does not have, and say so in its README; do not name one you
did not try it on.

An entry may also name what is fetched to install the plugin. Both come after `Contracts`, in
this order:

```xml
  <Version>1.4.0</Version>
  <Download>
    <Url>https://github.com/acme/meerkat-deploys/releases/download/v1.4.0/Acme.Deploys.zip</Url>
    <Sha256>9f86d081884c7d659a2feaa0c55ad015a3bf4f1b2b0b822cd15d6c15b0f00a08</Sha256>
  </Download>
```

`Url` is an `https` address of a zip that holds the files of the plugin at its top, as they lie in
its folder: `Acme.Deploys.dll`, `Acme.Deploys.xml` and the libraries it brings. `Sha256` is the
SHA-256 of that zip in lower case, from `sha256sum Acme.Deploys.zip` or
`(Get-FileHash Acme.Deploys.zip).Hash.ToLower()`. A zip that is not what the entry names is not
installed, so a new version of the plugin needs a pull request that changes `Version`, `Url` and
`Sha256`. Link to the file of one release, not to an address that changes what it serves.

A plugin made from the template brings a workflow for GitHub that builds such a zip:
`.github/workflows/release.yml` publishes a release with it when a tag such as `v1.4.0` is pushed,
and the release says what `Version`, `Url` and `Sha256` are. The sample plugin of this repository
is published the same way, by `.github/workflows/sample-plugin.yml` for a tag such as
`sample-v1.0.0`.

The README of the plugin should say what a reader has to know before installing it: what it can
change and on which machines, what it sends where, and how it is built and installed.

CI checks an entry against `registry/Plugins.xsd`, that its file is named like its `Id`, and that
the `Id` is not taken. The same check runs with:

```
dotnet run --project tools/Registry -- check registry
```

Once the pull request is merged, the entry is part of
`https://dominique-boerner.github.io/meerkat/registry/PluginList.xml`, which is built from all of
them. The page *Plugins* of the settings shows that list once the user asks for it, and keeps what
it read for the next time, with what fits
the system and the contracts of the Meerkat that runs, and opens the repository of a plugin in the
browser. For an entry that names a `Download`, it offers *Install*, and *Update* once the entry
names a later version than the one that is installed: the zip is fetched when the button is pressed,
checked against `Sha256`, and unpacked into the plugins folder when Meerkat starts the next time.
Until then *Undo* takes it back; nothing of a plugin runs before that start.
Being listed does not say
that a plugin was reviewed: what [Trust](#trust) says holds for every plugin on the list. An entry
is removed when its repository is gone, or when the plugin does harm.

### A list of your own

Plugins a team builds for itself, for its own servers or in its own language, do not belong in the
registry of Meerkat. The team keeps a list of its own instead, and everybody on it adds that list on
the page *Plugins*: a click on *from Meerkat plugin list* next to *Available* shows the lists, and
*Add list* there takes the address. Meerkat asks the address for its list once nothing more is
typed, says what it found, and adds the list only then. Its plugins stand next to the ones of the
registry, each card says which list it is from, and they are installed and updated the same way.

Such a list is built like the one of Meerkat. Take a folder that holds `Plugins.xsd` from
`registry/` and a folder `plugins` with one entry for each plugin, and let the tool write the list:

```
dotnet run --project tools/Registry -- build my-registry public
```

`public/PluginList.xml` is the file to publish, at an `https` address everybody on the team can
read. The address of the list and the `Url` of every download have to be `https`.

#### A list behind a sign-in

A list on a server of the team is often only read after a sign-in. Meerkat signs in with an access
token: where an address answers `401`, `403` or `404` when it is added, a field for the token
appears below it, and the list is added once the server answered with the list. Later the token is
changed or taken away in the row of the list, with *Change token*; a list that was added without
one gets one with *Add token*.

- The token is sent as `Authorization: Bearer <token>`. An address that wants a sign-in in the
  browser, with a page for it, is nothing Meerkat can read: use an address of the API of the
  server, which takes a token.
- It is sent to the host of the list and to no other. A download gets it when its `Url` lies on
  that host, at the same port; one that lies elsewhere is fetched without it. The list of Meerkat
  is always read without a token.
- It is kept by the secret store of the system (the Credential Manager of Windows, the keyring on
  Linux, the keychain of macOS) and not in the settings. Removing the list removes it.
- Everybody enters a token of their own, and one that may only read is enough.

On GitLab, for example, the list can lie in a repository and the zips in the package registry of a
project, and a token with the scope `read_api` reads both:

```
https://gitlab.example.com/api/v4/projects/<id>/repository/files/PluginList.xml/raw?ref=main
https://gitlab.example.com/api/v4/projects/<id>/packages/generic/<name>/<version>/<file>.zip
```

Whether a server takes the token this way is quickly tried, before anybody adds the list:

```
curl -H "Authorization: Bearer <token>" "<address of the list>"
```

What holds for the registry holds here: once it is added, the list is read when the user presses
the button and not before, and a zip is installed only if it is what its entry names by `Sha256`. A plugin that two
lists name is taken from the first of them, and the list of Meerkat is the first, so a list that
was added does not replace a plugin of the registry. Every list can be switched off where it
stands; one that was added can also be removed, and what was kept of it goes with it. A list that
was added is marked *not reviewed*: nobody at Meerkat looked at what it offers. A list is as
much to be trusted as whoever can write to it: add only the ones of people you would run code from.

### From the template to the list

The whole way in one place, with what the sample plugin of this repository has at each step. The
sample went it as any plugin does, so each of its files can be read as an example.

1. **Create the project.** `dotnet new meerkat-plugin -n Acme.Deploys` writes the project, a widget,
   the file the plugin says about itself and a workflow that publishes it, as
   [above](#starting-from-the-template). The sample is `samples/Meerkat.Plugins.Sample`.
2. **Say what it is.** Put the name, the author and a description into `Acme.Deploys.xml`, and add
   `Repository` once there is one. The file of the sample
   is `registry/plugins/Meerkat.Plugins.Sample.xml`; its project copies it next to the assembly.
3. **Try it.** `dotnet build -t:InstallPlugin` copies the plugin into the plugins folder; start
   Meerkat and see it on the page *Plugins* of the settings.
4. **Publish a version.** Push the project to GitHub, then a tag that names its version:

   ```
   git tag v1.0.0
   git push origin v1.0.0
   ```

   `.github/workflows/release.yml` builds the plugin, packs `Acme.Deploys.zip` and publishes a
   release with it. It refuses a tag that names another version than the project. Started by hand
   from the *Actions* page, it builds and packs and publishes nothing, which is a way to try it
   first. For the sample this is `.github/workflows/sample-plugin.yml` and the tag `sample-v1.0.0`,
   as the tags that begin with `v` are the versions of Meerkat here.
5. **Take what the release says.** Its notes hold the lines for the registry:

   ```xml
   <Version>1.0.0</Version>
   <Download>
     <Url>https://github.com/acme/meerkat-deploys/releases/download/v1.0.0/Acme.Deploys.zip</Url>
     <Sha256>…</Sha256>
   </Download>
   ```

   The
   [release of the sample](https://github.com/dominique-boerner/meerkat/releases/tag/sample-v1.0.0)
   shows what that looks like.
6. **Get listed.** Open a pull request to the repository of Meerkat that adds
   `registry/plugins/Acme.Deploys.xml`: the file of step 2 with those lines after `Contracts`, as
   [Getting listed](#getting-listed) describes. Once it is merged, the page *Plugins* offers the
   plugin with *Install*.
7. **Publish the next version.** Raise `Version` in the project, and in the file if it names one,
   push the tag, and open a pull request that changes `Version`, `Url` and `Sha256` of the entry.
   Whoever has the plugin installed is offered *Update*.

Two things differ for the sample, both because it lives in the repository of Meerkat: it references
the contracts as a project instead of the package `DominiqueBoerner.Meerkat.Abstractions`, and its
file lies in `registry/plugins` from the start instead of next to its project.

## Status and alerts

The status bar is always visible, so the shell is strict about what reaches it:

| Severity | Status bar | Panel |
|---|---|---|
| `Ok` | Green chip | No badge |
| `Warning` | Yellow chip; the alert is only counted ("+2 more hints"), unless it is marked `Prominent`, which gives it a yellow card | Yellow badge on the widget's tab |
| `Error` | Red chip and a card with title, detail and age | Red badge on the widget's tab |

Choose severities with that in mind:

- Use `Error` for things that are broken and that the user would want to know about immediately, such
  as a failed pipeline or an unreachable service.
- Use `Warning` for things worth knowing that can wait, such as a review request.
- Mark a warning as `Prominent` only if it explains trouble the user is about to run into elsewhere,
  such as a disturbance of a service they depend on. It then gets a card like an error does.
- Do not raise an alert for a state the user chose, such as a container they stopped, or for a widget
  that is simply not set up yet. Return a null `Status` in the latter case.
- Set `Since` to the moment the condition was first observed and keep it stable across refreshes; the
  shell shows it as the alert's age and uses it to order cards.
- Show the same problem on your page, with the actions to resolve it. A click on the card only opens
  your page; it cannot act on the problem.

## Status cards and hotkeys

A widget can keep something in view below the status bar by returning a `WidgetStatusCard`: a title
and a few lines, each optionally struck through. Only do this on the user's request, for example
behind a pin button, and return null otherwise. A click on the card opens your page, so a card can be
read but not operated.

A widget can also offer global hotkeys:

```csharp
public IReadOnlyList<WidgetHotkey> Hotkeys =>
[
    new("quick-note", "Quick note", "Ctrl+Alt+N", ShowCaptureWindow),
];
```

The shell registers them while the widget is enabled, lists them on the *General* page of the
settings so the user can change the combination, and calls the handler on the UI thread. The id
identifies the hotkey in the stored settings, so keep it stable. A hotkey should do something that is
worth interrupting the user's work for, such as opening a window of your own for a quick entry.

## Actions

The shell has a search for actions that opens above any window with a global hotkey. A widget adds
to it by returning `WidgetAction`s, so that the user can act without opening the panel first:

```csharp
public IReadOnlyList<WidgetAction> Actions =>
[
    new()
    {
        Id = "empty-recycle-bin",
        Title = "Empty recycle bin",
        Hint = "1.2 GB",
        Confirm = _ => new WidgetActionConfirmation("Empty the recycle bin?", "This cannot be undone.", "Empty"),
        Run = async (_, cancellationToken) =>
        {
            await EmptyAsync(cancellationToken);
            return WidgetActionResult.Success("The recycle bin is empty");
        },
    },
];
```

`Actions` is read on the UI thread every time the search opens, so the list and its hints may follow
the state of the widget; leave out what is not possible right now, and keep the getter cheap.

- **Targets.** An action that applies to one of several things returns them from `Targets`, in
  groups; the search then asks for one in a second step and hands it to `Run`. A target the action
  cannot be applied to is listed with the reason in `Unavailable`, so that nobody looks for it in
  vain, but cannot be chosen. Identify targets by an id and look them up again in `Run`: time has
  passed since they were listed.
- **Confirmation.** `Confirm` may return a question for what cannot be undone and for what others
  would notice, such as a change on another machine. Do not ask for everything.
- **Result.** `WidgetActionResult.Done` closes the search without a word, for an action whose result
  shows itself, such as a page that opens. `Success` says a sentence that is shown for a moment.
  `Failure` stays until it was read and offers to open the page of the widget, so show the problem
  there too. Await what the action does and report how it really ended, not that it was started.
- **Free text.** One action may set `RunWithText`; it is offered what the user typed when nothing
  matched it. The Notes widget saves such text as a quick note.
- To show the result on your page, ask `IOverlayCommands.ShowWidget` for it.

Write titles as requests ("Restart container") and keep the id stable; the actions used last are
remembered under it.

## Actions for a machine

Some of what a plugin does belongs to one of the machines that are shared between the widgets. Such an
action is offered where the machine is shown: the Server widget puts it into the menu of the machine's
card and into the action search, without knowing anything about the plugin behind it.

The menu opens with the button on the card or a right click. It lists what Meerkat offers for the
machine, then what each plugin added under the name of the plugin, and marks an entry that has
something chosen ("choose") or asks first ("asks first"). What an action asks, the choices it offers
and how it ended are shown in that menu; with the menu closed, the card says what runs and what went
wrong. `samples/Meerkat.Plugins.MachineDemo` adds one action of each kind and reaches no machine, to
see all of that without writing a plugin.

An action is added through `IMeerkatApp`, like everything a plugin adds to Meerkat (see
[Extending Meerkat](#extending-meerkat)). It is added once and asked about for every machine:

```csharp
app.Machines.Actions.Add(new MachineAction
{
    Id = "restart-service",
    Label = "Restart service …",
    SearchLabel = "Restart the service on a server",
    AppliesTo = machine => machine.IsOnline && IsSetUpFor(machine.Id),
    Confirm = (machine, _) => new WidgetActionConfirmation($"Restart the service on {machine.Name}?", "Everyone is signed out.", "Restart"),
    RunningText = (_, _) => "Restarting the service …",
    Run = (machine, _, cancellationToken) => RestartAsync(machine.Id, cancellationToken),
});
```

- `AppliesTo` is called on the UI thread, once per machine and often. Answer from what the plugin
  already knows; do not reach the machine there. Say no for a machine the plugin is not set up for.
  Without it the action is offered for every machine.
- `Run` shows its result with the machine: `Message`, and `Detail` below it. A failure stays until the
  user dismisses it. An exception is shown as a failure.
- For something that is chosen first, set `Chooser`: it loads the choices when the user picked the
  action, the card lists them, and `Confirm` and `Run` get the chosen one. Asked from the action search,
  the card is shown for it.
- Keep `Id` stable: the action search lists the action once and lets the user pick the machine. Adding
  the same `Id` again replaces the earlier action.
- For what a machine that does not answer needs, such as switching it on, set `ShowOnOfflineCard`: the
  card of such a machine then has a button with the `Label`, and menus list the action first. Offer it
  whether the machine answers or not; the widget that shows the machine decides when the button is of use.
- `Add` returns what takes the action back. A widget that adds actions in `StartAsync` disposes it in
  `StopAsync`, so that a widget that is switched off offers nothing. What a plugin without a widget adds
  in `Load` stays for as long as Meerkat runs.
- This needs the contracts 2.1. A Meerkat that brings 2.0 refuses a plugin built against 2.1.

A widget that shows machines itself can offer what plugins do for them: it calls
`app.Machines.ActionsFor(machine)` and listens to `app.Machines.Changed`. Each offer names whose it is
and holds the action as it is for that machine. It runs an action only when the user chose it, after
asking what its `Confirm` returns.

### The earlier way

The contracts 2.0 had these actions as a member of the widget, `IOverlayWidget.GetMachineActions`,
which only a widget could offer, and `IWidgetMachineActions` as the service that lists them. Both
still work and are marked as obsolete: what a widget returns from `GetMachineActions` is offered next
to what was added through `app.Machines`, and both lists answer the same. To move over, add a
`MachineAction` for each action instead: what `GetMachineActions` decided by returning it or not
becomes `AppliesTo`, `Title` becomes `Label`, `SearchTitle` becomes `SearchLabel`, and `Confirm`,
`RunningText`, `Run` and the `Load` of a chooser are handed the machine.

## Extending Meerkat

A plugin does not have to bring a widget. It can also add to what Meerkat and its widgets already
show: an action on a failed pipeline, for example, that the Git widget lists in the menu of the
pipeline. Such a plugin is an **extension**. A plugin may hold widgets, extensions or both.

Everything a plugin adds goes through one object, `IMeerkatApp`:

- A plugin without a widget implements `IMeerkatPlugin` in a public class. Meerkat creates it once
  at its start and calls `Load` with the app. The constructor may ask for the
  [services of the shell](#services-provided-by-the-shell).
- A widget asks for `IMeerkatApp` in its constructor, like for any other service.

```csharp
public sealed class LogHintsPlugin : IMeerkatPlugin
{
    public void Load(IMeerkatApp app) => app.Reports.Actions.Add(new Contribution<WidgetReportContext>
    {
        Id = "hints",
        Label = "Why?",
        AppliesTo = context => context.Report.Kind == "pipeline-failed",
        Run = async (context, cancellationToken) =>
        {
            var text = await context.Report.Read(cancellationToken);
            var lines = FindWhatStandsOut(text);
            return lines.Count == 0
                ? WidgetActionResult.Success("No line stands out.")
                : WidgetActionResult.Success(lines[0], string.Join(Environment.NewLine, lines));
        },
    });
}
```

- **Every addition has the same shape**, a `Contribution<TContext>`: an id, a label, optionally
  `AppliesTo`, and `Run`, which returns a `WidgetActionResult`. What differs from place to place is
  the context, which says what the user started it on. Today there are two such places, the
  [actions on reports](#actions-on-reports) and the [menu of a note](#the-menu-of-a-note). The
  [actions for a machine](#actions-for-a-machine) are added the same way and have the same four
  members, and more of their own, as such an action can ask first and have something chosen.
- **What is added belongs to the plugin.** Meerkat names the plugin where the addition shows and in
  the settings, under *Plugins*. Adding the same id again replaces the earlier one. `Add` returns
  something to dispose, for a widget that takes its additions back when it stops; a plugin that
  never does can ignore it.
- **`Load` only adds.** It runs on the UI thread before the widgets start; what takes time belongs
  into `Run`. An exception in `Load` is shown for the plugin in the settings and affects nothing
  else.
- **A plugin never puts a view into the page of another widget.** It hands back a result, and the
  widget the user clicked in shows it.

### The menu of a note

The widgets that come with Meerkat belong to the product, and a plugin can add to them where they
open a place for it. The Notes widget opens the menu of a note, the one behind a right click on it
in the list:

```csharp
app.Notes.NoteMenu.Add(new Contribution<NoteContext>
{
    Id = "word-count",
    Label = "Count words",
    Run = async (note, cancellationToken) =>
    {
        var text = await File.ReadAllTextAsync(note.FilePath, cancellationToken);
        return WidgetActionResult.Success($"{text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length} words");
    },
});
```

- A `NoteContext` holds the title of the note, the folders it is in, and the full path of its file.
  Notes are Markdown files: read and change the file, and the widget notices the change on its own.
  What the user was typing is written before `Run` is called.
- The entries of plugins stand in a part of their own in the menu, above the one that deletes, with
  the plugin as their tooltip. The scratchpad gets them too.
- `AppliesTo` is asked when the menu opens, so it sees which note the user pointed at; `Run` only
  once they chose the entry. Nothing else of the notes is handed to a plugin.
- The message of the result is shown at the top right of the page, where it otherwise says that the note was saved; a
  failure is shown there with its detail. Return `WidgetActionResult.Done` to say nothing.
- These types are in the namespace `Meerkat.Abstractions.Notes`.

### Writing notes

A plugin can also write notes, without knowing where they are kept. It needs the contracts 2.2:

```csharp
if (app.Notes.CanWrite)
{
    // A line in the quick notes of the scratchpad, stamped with the time, as Ctrl+Alt+N writes it.
    app.Notes.AddQuickNote("the test token expires on Friday");

    // A note of its own, here in the folder "Builds".
    var written = app.Notes.CreateNote("Nightly of 6 December", "## What failed\n\n- …", "Builds");
    if (!written.Succeeded)
    {
        return WidgetActionResult.Failure("The note was not written", written.Error);
    }
}
```

- `CanWrite` is true while the Notes widget runs. Without it both calls return a result that says
  so, and nothing throws.
- `CreateNote` never replaces a note. Where the title is taken, the note gets another one; the
  `NoteContext` of the result names the title, the folder and the file it ended up with. Folders are
  named with `/` between them and are created if they are missing.
- Both are called on the UI thread and return when the note is written. What went wrong is in
  `Error`, in words for the user.
- Write only what the user asked for, and tell them where it went: Meerkat does not mark a note as
  written by a plugin.

## Reports

A widget can let plugins read what it knows. A widget that watches pipelines offers the ones that
failed with the end of their logs this way; a plugin that explains failures, writes a summary or
posts to a chat reads them and offers actions on them, and neither has to know the other.

### Offering reports

Say what the widget shares, and list what there is to read right now:

```csharp
public string? ReportsDescription => "The free space of the drives it watches.";

public IReadOnlyList<WidgetReport> Reports =>
[
    new()
    {
        Id = "drive:C",
        Kind = "drive-low",
        Title = "The home directory is almost full",
        Severity = WidgetSeverity.Warning,
        Since = _lowSince,
        Read = async cancellationToken => $"C: has {await MeasureAsync(cancellationToken):0.0} GB free of 512 GB.",
    },
];
```

- **What you list is what plugins may read.** There is nothing the user has to allow first: whoever
  installed a plugin gave it their rights already. So list only what is meant to be read, and leave
  out what must not leave the widget. Without a `ReportsDescription` a widget shares nothing,
  whatever it lists.
- `Kind` says what sort of thing a report is about, as a word you choose and document, such as
  `pipeline-failed`. Whoever offers an action decides by it whether the action fits. There is no
  list of kinds; prefix what is not obvious with something of your own, as with the id of a widget.
- `Reports` is read on the UI thread, and often: keep the getter cheap, like `Actions`. What takes
  time, such as fetching a log, belongs into `Read`, which is only called when somebody wants the
  text.
- A report is plain text, written to be read without the widget's page next to it: say what it is
  about before the details. Offer one report per thing that is wrong, with its severity and since
  when, and where it helps one with `WidgetSeverity.Ok` that describes how things stand otherwise.
- Keep the `Id` stable while a report is about the same thing; readers use it to tell what is new,
  and what an action said stays with the report by it.
- Leave out what must not leave the widget. Whoever reads a report may pass it on, to a file or to a
  service on the internet, so remove tokens and passwords from logs before handing them out.

### Reading reports

`app.Reports` reads what the widgets share:

```csharp
foreach (var source in app.Reports.All())
{
    // source.WidgetId, source.WidgetTitle, source.Description, source.IsShared
    foreach (var report in source.Reports.Where(report => report.Severity == WidgetSeverity.Error))
    {
        var text = await report.Read(cancellationToken);
    }
}
```

- `All()` returns the running widgets that have something to share. One that is switched off or
  suspended is not among them. `IsShared` is always true; it is left from a switch Meerkat had up to
  2.1.
- Call `All()` on the UI thread. `Changed` is raised there when a widget started or stopped
  or offers something else, and when an action was added, started or finished. Do not answer it by
  raising `StatusChanged` unless your status did change.
- `Read` may take a while and may throw; a report you cannot read must not take yours down.
- Say in your own settings or on your page where what you read goes, above all if it leaves the
  computer.

### Actions on reports

A plugin adds an action with `app.Reports.Actions.Add`, as in the example
[above](#extending-meerkat). The widget the report belongs to offers it: the Git widget lists it in
the menu of the run, under the name of the plugin, and shows the answer below the run.

- An action is handed the report the user chose it on. `AppliesTo` is
  called whenever the actions are listed, so keep it cheap; without it the action is offered for
  every report.
- `Run` gets the report of the moment the user clicked, and may take as long as it needs; the
  widget shows that it is at work. A second click meanwhile waits for the same answer.
- Return what there is to say. `Message` is the line that says most, `Detail` what goes with it and
  may be several lines, such as the lines of a log with their numbers. Only state what the report
  shows, and quote it word for word, so that it can be checked.
- Return a failure, or throw, when it did not work: the widget shows the message, so write it for
  the user.
- Say in the result what was read and where it went, above all if it left the computer.

### Showing actions

A widget that offers reports shows the actions others added to them. Ask for them by the id of the
report:

```csharp
app.Reports.Changed += (_, _) =>
{
    foreach (var row in Rows)
    {
        // Label, Owner, IsRunning, Result, Run, Dismiss
        row.Actions = app.Reports.ActionsFor(Id, row.ReportId);
    }
};

// Behind the button of an action:
await action.Run(cancellationToken);
```

- Show a button for every action, with its `Label`, in the order they come, and name the `Owner`
  as its tooltip: the user should see whose answer they get.
- `ActionsFor` is empty for a report that is not offered right now. A widget without reports has
  nothing to do here.
- Look the actions up again whenever `Changed` is raised, and after you rebuilt your rows. Meerkat
  keeps what an action said until the user puts it away or the report is gone, so `Result` outlasts
  a refresh of your list.
- Show `Result` below what the report is about: the message, the detail in the font
  `Overlay.MonoFont` if it has one, and whether it failed. Offer to put it away with `Dismiss`.
- `Run` never throws; an action that failed says so in its result. While `IsRunning`, show that
  instead of the button.

## Services provided by the shell

Request these through constructor injection.

| Service | Use it to |
|---|---|
| `IOverlayState` | Read whether Meerkat is visible and whether the panel is open, and react to changes through `Changed`. |
| `IWidgetSettingsStore` | Load and save a settings object for your widget. It is stored as JSON in the user's settings file. |
| `IWidgetSecretStore` | Keep secrets such as access tokens in the keyring of the system (on Windows the Credential Manager) instead of the settings file. |
| `IOverlayCommands` | Ask the shell to open the settings window, the page of the settings on which machines are entered, a web address in the browser or the page of a widget in the panel. |
| `IPowerStatus` | Read whether the computer runs on battery, to hold back costly work. |
| `IMeerkatApp` | Add to what Meerkat and its widgets show, and read what widgets share, see [Extending Meerkat](#extending-meerkat). |
| `IWidgetMachineActions` | Obsolete: read what widgets offer for a machine as the contracts 2.0 had it, see [The earlier way](#the-earlier-way). |

A widget that needs to reach other machines can reference the `Meerkat.Ssh` project and request
`ISshClient`. It runs commands through the OpenSSH client of the system, so the user's SSH configuration,
agent and `known_hosts` apply, and it never accepts a host key on its own. What the configuration
forwards to a machine, such as the agent or ports, is not forwarded for a command. Poll with
`HostKeyPolicy.Strict`; use `AcceptNew` only for something the user just asked for, as it asks them to
confirm the fingerprint of a host that is not known yet. `ReplaceChanged`, which needs the contracts 2.3, also
asks them about a key that differs from the one that is trusted, and puts it in its place only once they
confirmed it: use it for nothing but a button that says so.

## Behaving well

- **Keep reporting while the panel is closed.** The status bar depends on it. Only stop polling while
  `IOverlayState.IsVisible` is `false`, which means the user has hidden Meerkat.
- **Keep the UI thread free.** `StartAsync`, `StopAsync` and all view code run on the UI thread;
  move I/O and process calls to background work and return quickly.
- **Stop cleanly.** `StopAsync` should cancel background work and release resources. The shell stops
  waiting after a few seconds.
- **Fail loudly.** If `View` or `StartAsync` throws, the shell suspends the widget, logs the
  exception, reports it in the status bar and offers a restart. Prefer that over swallowing errors
  you cannot handle.

## Settings

Keep settings in a plain class and persist it with `IWidgetSettingsStore`:

```csharp
public sealed class DiskSettings
{
    public string Drive { get; set; } = "C";
}

var settings = settingsStore.Load<DiskSettings>("disk");
settingsStore.Save("disk", settings);
```

To let users edit them, say what can be set and let Meerkat draw the page: return an
`IWidgetSettings` from `Settings`. The page then looks like every other page of the settings, and a
switch or a choice needs no view. This needs the contracts 2.4.

```csharp
public sealed class DiskWidgetSettings(IWidgetSettingsStore store) : IWidgetSettings
{
    private DiskSettings _settings = store.Load<DiskSettings>("disk");

    public string Description => "Which drive Meerkat watches and when it warns you.";

    public IReadOnlyList<WidgetOption> Options =>
    [
        new WidgetToggleOption
        {
            Title = "Warn when the drive is nearly full",
            Hint = "An error in the status bar once less than a tenth is free.",
            Default = true,
            Get = () => _settings.Warn,
            Set = value => Store(() => _settings.Warn = value),
        },
        new WidgetChoiceOption
        {
            Title = "Refresh",
            Choices = [new("fast", "Fast"), new("normal", "Normal"), new("economical", "Economical")],
            Default = "normal",
            Get = () => _settings.Refresh,
            Set = value => Store(() => _settings.Refresh = value),
        },
        new WidgetTextOption
        {
            Title = "Drive",
            IsAdvanced = true,
            Default = "C",
            Get = () => _settings.Drive,
            Set = value =>
            {
                if (!Directory.Exists($"{value}:\\"))
                {
                    return $"There is no drive {value}.";
                }

                Store(() => _settings.Drive = value);
                return null;
            },
        },
    ];

    private void Store(Action change)
    {
        change();
        store.Save("disk", _settings);
    }
}
```

| Option | Drawn as | |
|---|---|---|
| `WidgetToggleOption` | A switch | Something that is on or off. |
| `WidgetChoiceOption` | Up to three answers as buttons side by side, more as a list | `Get` and `Set` speak of the `Id` of a `WidgetChoice`; the user reads its `Title`. |
| `WidgetTextOption` | A field | Handed over when the user leaves the field or presses Enter. `Set` returns null once the value is stored, or what is wrong with it in a sentence, which is shown below the field; a value that was refused is not stored. `IsCode` is for what is read letter by letter, such as a path. |

Every option has a `Title` and may have a `Hint`, a line below the title that says what the option
means. That line is where an explanation goes; there are no tooltips to find.

- `Description` is the line below the title of the page.
- `IsAdvanced` is for what few change. Meerkat folds those options away under *Advanced settings*,
  says how many of them differ from their `Default`, and sets them back with *Reset to defaults*. So
  give every option the default of a widget nobody configured.
- `IsAvailable` leaves an option out while it cannot be set, such as the details of something that is
  switched off. It is asked again after every change.
- `CreateSection()` returns what a list of options cannot say, such as a list of machines or a
  sign-in, as a control the widget draws itself. It is shown at the top of the page, above the
  options. Return a fresh control every time; the rules below for a page hold for it. Give its
  headings the theme `Overlay.ColumnHeader`.
- `OptionsTitle` is a heading above the options that are in view, such as "Show", for a page whose
  section has headings as well. Meerkat writes it in capitals.
- Raise `Changed` on the UI thread when a value changed for another reason than the user setting an
  option on the page, such as a change the section made. Meerkat reads the options again then.

`Options` is read once when the settings window opens, and `Get` whenever the page is drawn anew, so
keep both cheap. The setters run on the UI thread.

### A page the widget draws by itself

Before the contracts 2.4 a widget drew its whole page: it returns an `IWidgetSettingsPage` from
`SettingsPage`, and the shell embeds the view returned by `CreateView()`, which is called every time
the settings window opens and must return a fresh view that reflects the stored values. Both are
marked as obsolete. Such a page is still shown, and a widget that has to run in a Meerkat with
earlier contracts keeps it next to `Settings`: where both are there, Meerkat draws the options and
does not ask for the page. No widget of Meerkat draws its page itself any more; write new pages as
options.

The settings window has no save button, so a page or a section stores every change itself:

- Save as soon as a value is complete and valid, and let the widget follow at once. A choice or a
  check box is complete when it changes; a text field when it loses the focus or holds a valid value.
- Do not store what is not valid yet. Say next to the field what is wrong and keep the value stored
  last until it is right.
- Something that takes several fields, such as a new entry of a list, is a draft until the user
  confirms it; store the list then.
- Keep explanations out of the page. Put them into the tooltip of a small info symbol next to the
  label: `<ContentControl Theme="{DynamicResource Overlay.Info}" ToolTip.Tip="…" />`.

The settings file can also be edited by hand while Meerkat runs. `IWidgetSettingsStore.Reloaded` is
raised when that happened; load your settings again then instead of keeping the object you had.

A widget that reaches other machines over SSH does not keep their addresses itself. Request
`MachineRegistry` from `Meerkat.Ssh`, store only the ids of the machines you use together with what
you do with them, and let the user choose among the machines on your page.

## Styling

`Meerkat.Abstractions` ships the theme used by the shell (`Themes/OverlayTheme.axaml`). Buttons, text
boxes, combo boxes, check boxes, sliders and scroll bars are styled automatically. Reference colors,
fonts and named styles with `DynamicResource` so your widget matches the rest of Meerkat:

```xml
<TextBlock Text="12 running"
           Foreground="{DynamicResource Overlay.TextMuted}"
           FontFamily="{DynamicResource Overlay.MonoFont}" />
<Button Theme="{DynamicResource Overlay.IconButton}" Content="&#xE72C;" ToolTip.Tip="Refresh" />
```

Meerkat has a dark and a light look, and the user chooses between them. The colours of the theme exist
for both, so a view that takes them with `DynamicResource` follows without doing anything.
`StaticResource` keeps the colour it found first, and a colour written
out (`#FF1C1F26`) is the same in both looks. Where a view needs a colour the theme does not have, give
it once for each look:

```xml
<UserControl.Resources>
    <ResourceDictionary>
        <ResourceDictionary.ThemeDictionaries>
            <ResourceDictionary x:Key="Dark">
                <SolidColorBrush x:Key="CodeSurface" Color="#FF0F1115" />
            </ResourceDictionary>
            <ResourceDictionary x:Key="Light">
                <SolidColorBrush x:Key="CodeSurface" Color="#FFF6F7F9" />
            </ResourceDictionary>
        </ResourceDictionary.ThemeDictionaries>
    </ResourceDictionary>
</UserControl.Resources>
```

Commonly used keys:

| Kind | Keys |
|---|---|
| Brushes | `Overlay.Text`, `Overlay.TextMuted`, `Overlay.Accent`, `Overlay.Success`, `Overlay.Warning`, `Overlay.Danger`, `Overlay.SurfaceRaised`, `Overlay.Border`, `Overlay.Hover` |
| Fonts | `Overlay.UiFont`, `Overlay.MonoFont`, `Overlay.IconFont` |
| Control themes | `Overlay.Button`, `Overlay.PrimaryButton`, `Overlay.IconButton`, `Overlay.Chip`, `Overlay.Meter`, `Overlay.ColumnHeader`, `Overlay.Hint`, `Overlay.FormLabel` |

A named style is a control theme, set with `Theme`, and an element has only one. For variations of
your own on top of it, use classes and a style in your view: `<TextBlock Classes="value" />` with
`<Style Selector="TextBlock.value">`.

### Icons

`Icon` of a widget or an alert, and every text in `Overlay.IconFont`, is a glyph of the icon font
that comes with the theme. It has these icons, at the code points they have in Segoe Fluent Icons,
and no others; a code point that is not in the list shows nothing:

| Code point | Icon | Code point | Icon | Code point | Icon |
|---|---|---|---|---|---|
| `E70B` | QuickNote | `E74D` | Delete | `E8BB` | ChromeClose |
| `E70D` | ChevronDown | `E765` | KeyboardClassic | `E8D7` | Permissions |
| `E70E` | ChevronUp | `E768` | Play | `E8F4` | NewFolder |
| `E710` | Add | `E769` | Pause | `E8FD` | BulletedList |
| `E711` | Cancel | `E76C` | ChevronRight | `E916` | Stopwatch |
| `E712` | More | `E774` | Globe | `E930` | Completed |
| `E713` | Setting | `E7B8` | Package | `E943` | Code |
| `E718` | Pin | `E7BA` | Warning | `E977` | PC1 |
| `E71A` | Stop | `E7C3` | Page | `E9D9` | Diagnostic |
| `E721` | Search | `E823` | Recent | `E9F9` | ReportDocument |
| `E72C` | Refresh | `E838` | FolderOpen | `EA18` | Shield |
| `E72E` | Lock | `E840` | Pinned | `EA39` | ErrorBadge |
| `E738` | Remove | `E8A5` | Document | `ED1A` | Hide |
| `E73A` | CheckboxComposite | `E8A7` | OpenInNewWindow | `EDA2` | HardDrive |
| `E73E` | CheckMark | `E8B7` | Folder | | |
| `E749` | Print | | | | |

For an icon that is not among them, a plugin brings a font of its own as an `AvaloniaResource` and
names it in its view; the `Icon` of the widget itself can only be one of the list.

The panel provides the background; your view only provides the content. The page is about 640
device-independent pixels wide and 540 high until the user drags the panel larger, and it can be as
narrow as 480.

## Reference implementations

`samples/Meerkat.Plugins.Sample` is the smallest plugin there is, and
`samples/Meerkat.Plugins.LogHints` one without a widget: it [extends Meerkat](#extending-meerkat)
with an action on what widgets report, which answers with the lines that stand out.

`src/Meerkat.Widgets.Docker` is a complete widget that uses most of what is described here: status
and alerts, a header view, a settings page, an embedded log viewer, polling that pauses while hidden,
and view models covered by unit tests.

`src/Meerkat.Widgets.Git` shows how to talk to a web API: two providers behind one interface, a token
kept in the secret store, error states for expired tokens and rate limits, and tests that replace the
HTTP layer with canned responses. It also offers [reports](#reports), one per run that failed with
the end of its log, and [shows the actions](#showing-actions) of plugins on the rows of those runs.

`src/Meerkat.Widgets.Server` monitors several independent targets: one polling loop per host with its
own interval, alerts that keep the time a problem started, a list that sorts itself by severity, and
a settings page with a list and an edit form.

`src/Meerkat.Widgets.Services` polls web addresses that belong to others: one request per check with
a floor for the interval, a failed check that is kept apart from a bad state, prominent warnings,
and a settings form with a test request.

`src/Meerkat.Widgets.Notes` works without any polling: it keeps its data in files, watches them for
changes made elsewhere, offers global hotkeys with a window of its own, and pins a card below the
status bar.
