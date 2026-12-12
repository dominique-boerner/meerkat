# The registry of plugins

The plugins for Meerkat that their authors asked to be listed: one file for each in `plugins`, named
like the `Id` in it. `Plugins.xsd` says what an entry looks like.

From these files the website gets one list,
[`registry/PluginList.xml`](https://dominique-boerner.github.io/meerkat/registry/PluginList.xml), which
is what a reader of the registry asks for: the settings of Meerkat show it on the page *Plugins*,
once the user asks for it. The list names plugins and links to them. A plugin whose entry names a
download is
installed from it when the user asks Meerkat to, and only if what is fetched has the SHA-256 the
entry names. An entry says nothing about whether a plugin can be trusted: read its source
before you install it.

To add a plugin of yours, see
[Getting listed](../docs/plugins/publishing.md#getting-listed). How an entry says what its plugin can
do and what for is in
[Saying what your plugin can do](../docs/plugins/publishing.md#saying-what-your-plugin-can-do). To check the entries as CI does:

```
dotnet run --project tools/Registry -- check registry
```

## What is looked at before a plugin is listed

A pull request that adds or changes an entry is checked by the workflow *Check a plugin*. For an
entry that names a download it writes a report, as a comment on the pull request, which is what
the review starts from. The check decides nothing, and it does not say that a plugin can be
trusted. It fails where one of these does not hold:

1. **Download.** The file can be fetched, is no larger than Meerkat fetches (100 MB), and has the
   SHA-256 the entry names.
2. **Content.** Nothing of the plugin is run for this.
   - The zip has `<Id>.dll` and `<Id>.xml` at its top, which is where Meerkat looks for them.
   - `<Id>.xml` says the same `Id` and `Contracts` as the entry, and the same `Version` if it
     names one. The assembly states the `Version` of the entry.
   - The assembly is built against the contracts of the major version the entry names, in a
     minor version `main` has.
   - The contracts themselves, `Meerkat.Abstractions.dll` and `Meerkat.Ssh.dll`, are not in the zip.
   - Native libraries are listed with the system they are for, beside the `Platforms` of the entry.
3. **What it can do.** Read from the metadata of the assemblies, and listed, not judged: starting
   programs, the network, files, the registry of Windows, native code by library and function,
   loading code while it runs, and what it asks Meerkat for: accounts, the secret store, the notes
   (reading them, writing them, and adding to the menu of a note), what the widgets report,
   machines and SSH. What the plugin itself calls is named; of a library it brings, only that it does.
   What is reached through reflection is not seen.

   This is held against what the author declares in the `Capabilities` of the entry. The report has
   a table for it: for each ability whether it was found in the code, whether it is declared, and
   the sentence of the author word for word, so that the review reads what the author says beside
   what the code does.
   - What needs trust has to be declared: the check fails where accounts, secrets, SSH, programs,
     native code, loading code or reading the notes (`accounts`, `secrets`, `ssh`, `programs`,
     `native-code`, `loads-code`, `notes`) was found and the entry does not declare it. An entry
     without `Capabilities` declares nothing.
   - What is common (`writes-notes`, `reports`, `registry`, `network`, `files`) and not declared is
     named, and does not fail the check.
   - What is declared and was not found is named too, and does not fail it: a plugin may reach for
     it in a way that is not seen.
   - `<Id>.xml` in the zip may leave `Capabilities` out; where it has them, they are those of the
     entry, with the same sentences.

   The ids, what tells each, and what the sentence is to say are in
   [Saying what your plugin can do](../docs/plugins/publishing.md#saying-what-your-plugin-can-do).
   An entry that was listed before gets its declaration with the next version of its plugin: the
   check looks only at the entries a pull request adds or changes.
4. **Where it is from.** The download is a file of a release of the repository the entry names, on
   github.com, and the tag of that release exists.
5. **Loading it.** The plugin is put into a Meerkat built from `main`, on Windows and on Linux
   where the entry names them. Meerkat has to start, list the plugin as loaded, open its panel and
   quit, and nothing it writes into its error log may name the plugin.

No service is asked whether the download is malware.

To run the steps 1 to 4 for your entry before you open the pull request:

```
dotnet run --project tools/PluginCheck -- check registry report.md <Id>
```

And the fifth, with a Meerkat you built and no other one running:

```
dotnet run --project tools/PluginCheck -- fetch registry <Id> unpacked
./build/Test-Start.ps1 -Plugin unpacked/<Id>
```
