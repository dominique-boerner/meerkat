# When a plugin does not work

Meerkat says why it does not load a plugin, and writes down what a widget throws. This page lists
what it says, and what to do about it.

Look at the *Plugins* page of the settings first. It lists every plugin that was found, with its
version and its widgets, and says why one does not work:

| Meerkat says | What to do |
|---|---|
| The folder holds no *Name*.dll. A plugin's assembly is named like its folder. | Name the folder like the assembly. `InstallPlugin` does. |
| It holds no public class that implements IOverlayWidget or IMeerkatPlugin. | Make the class of the widget or of the plugin `public` and not abstract. |
| It is not built against Meerkat.Abstractions, so it is no plugin for Meerkat. | Reference the package of the contracts. |
| It needs Meerkat.Abstractions 2.4, this Meerkat brings 2.3. Update Meerkat. | Update Meerkat, or build against the older version of the contracts; see [Versions](project.md#versions). |
| It was built for Meerkat.Abstractions 1.5, this Meerkat brings 2.0. The plugin has to be rebuilt. | Reference the new major version, and follow [what changed](moving-to-2.md). |
| *Widget* uses the id '…', which another widget has already; it is not used. | Choose an id with a prefix of your own. |
| *Widget* could not be created: … | The constructor threw, or asks for something Meerkat does not offer. |
| Another plugin of the same name was found first; this one is not used. | The plugin lies in both plugins folders. The one of the user wins. |

The plugin is not in the list at all? Then it is not in a folder below
`%LocalAppData%\Meerkat\plugins`, on Linux `~/.local/share/Meerkat/plugins`, on macOS
`~/Library/Application Support/Meerkat/plugins`. *Open plugins folder* on the same page leads there.

## The error log

What a widget throws is written to `%AppData%\Meerkat\error.log`, on Linux
`~/.config/Meerkat/error.log`, on macOS `~/Library/Logs/Meerkat/error.log`, with the stack trace.

## The debugger

`InstallPlugin` builds for debugging and copies the symbols along. Start Meerkat, attach the
debugger of your editor to the process `Meerkat`, and breakpoints in the plugin are hit.

## The build cannot copy the plugin

Meerkat is still running. Exit it; a loaded plugin keeps its files open.
