# Settings of a widget

A widget keeps its settings in a plain class and says what can be set. Meerkat stores them, and draws the page on which the user sets them.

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
| `WidgetAccountOption` | The field for an account | For a widget that signs in somewhere: the user chooses one of their accounts of the `Kind` the widget names (a token unless it says otherwise) or adds one, see [Accounts](services.md#accounts). `Get` and `Set` speak of the `Id` of the account; `Set` gets null when the account was removed. *Reset to defaults* leaves it as it is. Needs the contracts 2.5. |
| `WidgetActionOption` | A button, or a link | Something to press. With `Run` it is a button with the `Label`: it is busy while the action runs, and the message of the `WidgetActionResult` it returns stands below it, green for what went well and red for what did not, until something on the page changes. With `Url` it is a link that opens the address in the browser. Set one of the two. It needs the contracts 2.5. |
| `WidgetListOption` | Rows, and a row that adds one | A list the user edits by typing, such as ports to watch. `Columns` names the one or two texts of an entry; a column that `IsShort` is narrow, and the last one takes the room. `Get` reads the entries, `Add` stores a new one at the end and returns null or what is wrong with it in a sentence, which is shown below the list while the entry stays in its fields. `Remove` takes the entry at a place; nothing is asked before, and *Undo* hands it to `Add` again. An entry is not edited in place. It needs the contracts 2.5. |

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

## A page the widget draws by itself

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
