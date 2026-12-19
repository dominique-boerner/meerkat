# Settings

The settings have no save button: every change is stored and applied the moment you make it, and all of it is kept in one readable file.

![The settings window in the dark look, on its page General](../images/settings-dark.png)

![The same window in the light look](../images/settings-light.png)

Open the settings from the tray icon or the gear button in the panel. There is nothing to save:
every change is stored and applied the moment you make it. The window grows when you drag its right or
lower edge, and opens at that size the next time.

- *General* holds what concerns Meerkat as a whole: starting with Windows, the monitor Meerkat
  appears on, and under *Appearance* its look: dark, light, or as your system is. *Hide Meerkat from screen sharing* keeps all of its windows out of what others see of
  your screen, in a call or a recording, while you go on seeing them; your own screenshots leave
  Meerkat out as well then. *Keep Meerkat in front* is the pin of the status bar: off, other windows
  can cover the status bar and the panel. What few change, such as the opacity of the status bar, is folded away
  under *Advanced settings*. Among them is *Keep a distance from the screen edges*: off, the status
  bar, its cards and the panel go right up to the edge of the screen. *Panel over the full height of
  the screen* lets the panel reach from the top to the bottom. The fold says how many of its settings differ from what Meerkat starts
  with, marks those, and sets them back with *Reset to defaults*.
- *Shortcuts* holds all hotkeys: those of Meerkat and those the widgets bring.
- *Machines* is where other machines are entered, once for all widgets: name, address, user, port
  and how to sign in. See [Other machines](machines.md).
- *Accounts* is where sign-in details are entered, once for everything that needs them. An account
  has a name, such as "GitLab Acme, read only", and one of four kinds: a token, a user name and
  password, an ID and secret, or a key file with up to two IDs. A widget or a plugin that signs in
  somewhere then only asks which account to use, and offers the accounts of the kind it needs. A
  secret is kept in the keyring of your system, never in the settings file, and is not shown again
  once it is entered; of a key file Meerkat keeps the content, so the file can go afterwards. The
  row of an account says who uses it. *Renew* puts new details in the place of ones that ran out,
  for everything that uses the account; *Remove* names who loses access before it deletes the
  secret. Where the keyring no longer holds the secret, as after moving to another computer, the
  row says so and *Enter again* takes it anew. Whatever you choose an account for gets its
  details, a plugin as well.
- *About* says which version runs and holds everything about updates: looking for one, the release
  notes of a newer version, and how updates are looked for. See [Updates](updates.md).
- Every widget has a page of its own, with the switch that turns the widget on and off. A widget
  that is switched off offers no settings and no hotkeys until it is switched on again; what was set
  for it is kept. *Full screen* under *In the panel* lets the panel fill the screen, apart from the
  taskbar, while the page of the widget is shown. A widget may suggest it, and then it is on until
  you switch it off; the switch is marked where you chose otherwise than the widget.

Everything is stored as JSON in `%AppData%\Meerkat\settings.json`, which *settings.json* at the
foot of the list of pages opens. A few values are only found there, such as exact polling intervals
(`CustomListIntervalSeconds` and its siblings) or the number of log lines kept (`MaxLogLines`).
Meerkat takes over what you save in the file right away. Errors are logged to
`%AppData%\Meerkat\error.log`, which *Open log* on the *About* page opens; the line below it names
the version, the system and the runtime, for a report of a problem.

On Linux both files are in `~/.config/Meerkat`. On macOS the settings are in
`~/Library/Application Support/Meerkat` and the log is in `~/Library/Logs/Meerkat`.
