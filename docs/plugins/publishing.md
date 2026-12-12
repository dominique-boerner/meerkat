# Giving a plugin to others

A plugin says who made it and what it does, can be listed so that Meerkat installs it from its settings, and a team can keep a list of its own.

## What a plugin says about itself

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

## Getting listed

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

An entry that names a download is looked at further: that the file has the `Sha256`, that the zip
has `<Id>.dll` and `<Id>.xml` at its top and no contracts in it, that the assembly states the
`Version` and is built against the `Contracts` of the entry, that the download is a file of a
release of the `Repository`, and that a Meerkat built from `main` loads the plugin on the systems
the entry names. What the plugin can do, such as starting programs or using the network, is
listed for whoever reviews the pull request. The report is left as a comment on the pull request;
what is looked at, and how to run it before you open the pull request, is in
[the README of the registry](https://github.com/dominique-boerner/meerkat/blob/main/registry/README.md#what-is-looked-at-before-a-plugin-is-listed).

Once the pull request is merged, the entry is part of
`https://dominique-boerner.github.io/meerkat/registry/PluginList.xml`, which is built from all of
them. The page *Plugins* of the settings shows that list once the user asks for it, and keeps what
it read for the next time, with what fits
the system and the contracts of the Meerkat that runs, and opens the repository of a plugin in the
browser. For an entry that names a `Download`, it offers *Install*, and *Update* once the entry
names a later version than the one that is installed: the zip is fetched when the button is pressed,
checked against `Sha256`, and unpacked into the plugins folder when Meerkat starts the next time.
Until then *Undo* takes it back; nothing of a plugin runs before that start.
A user who switched on *Keep plugins up to date* gets a later version without pressing *Update*,
if it can do no more than the one that is installed; see [Updates](../use/updates.md#plugins).
A version that reaches for more than the one before it waits for the user there as well, so say
in the pull request what it reaches for now.
Being listed does not say
that a plugin was reviewed: what [Trust](project.md#trust) says holds for every plugin on the list. An entry
is removed when its repository is gone, or when the plugin does harm.

## A list of your own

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

### A list behind a sign-in

A list on a server of the team is often only read after a sign-in. Meerkat signs in with the access
token of an account, which is entered once on the page *Accounts* of the settings: where an address
answers `401`, `403` or `404` when it is added, a field to choose the account appears below it
(*New account …* adds one on the spot), and the list is added once the server answered with the
list. Later the account is changed or let go of in the row of the list, with *Change account*; a
list that was added without one gets one with *Choose account*. A token that ran out is renewed on
the page *Accounts*.

- The token is sent as `Authorization: Bearer <token>`. An address that wants a sign-in in the
  browser, with a page for it, is nothing Meerkat can read: use an address of the API of the
  server, which takes a token.
- It is sent to the host of the list and to no other. A download gets it when its `Url` lies on
  that host, at the same port; one that lies elsewhere is fetched without it. The list of Meerkat
  is always read without a token.
- It is kept with its account by the secret store of the system (the Credential Manager of Windows,
  the keyring on Linux, the keychain of macOS); the settings only keep which account a list uses.
  Removing the list leaves the account, which may sign in elsewhere too.
- Everybody enters a token of their own, and one that may only read is enough.
- A token that a version before the accounts kept for a list becomes an account by itself, named
  "Plugin list (host)".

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
the button and not before, and a zip is installed only if it is what its entry names by `Sha256`.
*Keep plugins up to date* reads a list that was added only where the user switched that on in the
row of the list: nobody reviews what such a list offers, and its access token is sent without a
button being pressed. A plugin that two
lists name is taken from the first of them, and the list of Meerkat is the first, so a list that
was added does not replace a plugin of the registry. Every list can be switched off where it
stands; one that was added can also be removed, and what was kept of it goes with it. A list that
was added is marked *not reviewed*: nobody at Meerkat looked at what it offers. A list is as
much to be trusted as whoever can write to it: add only the ones of people you would run code from.

## From the template to the list

The whole way in one place, with what the sample plugin of this repository has at each step. The
sample went it as any plugin does, so each of its files can be read as an example.

1. **Create the project.** `dotnet new meerkat-plugin -n Acme.Deploys` writes the project, a widget,
   the file the plugin says about itself and a workflow that publishes it, as
   [above](project.md#starting-from-the-template). The sample is `samples/Meerkat.Plugins.Sample`.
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
   Whoever has the plugin installed is offered *Update*, and gets the version without it where
   *Keep plugins up to date* is switched on and the version can do no more than the one before.

Two things differ for the sample, both because it lives in the repository of Meerkat: it references
the contracts as a project instead of the package `DominiqueBoerner.Meerkat.Abstractions`, and its
file lies in `registry/plugins` from the start instead of next to its project.
