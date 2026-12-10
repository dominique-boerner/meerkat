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
[Getting listed](../docs/plugins/publishing.md#getting-listed). To check the entries as CI does:

```
dotnet run --project tools/Registry -- check registry
```
