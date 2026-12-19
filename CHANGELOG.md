# Changelog

All notable changes to Meerkat are documented in this file. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and versions follow
[Semantic Versioning](https://semver.org/spec/v2.0.0.html).

The section of a version becomes the text of its GitHub release and is what Meerkat shows under
"What's new" when it offers the update.

## [Unreleased]

### Added

- *Panel over the full height of the screen* under *Advanced settings*. Switched on, the panel
  reaches from the top of the screen to the bottom, apart from the taskbar, on every page. It keeps
  the width you chose, and dragging its corner changes only that.

## [2.12.0] - 2026-12-18

### Added

- The page of a widget can fill the screen. *Full screen* under *In the panel* on the page of the
  widget in the settings lets the panel take all of the screen apart from the taskbar while that page
  is shown. Its tabs and its head stay, and another tab gets the size you chose again. A widget may
  suggest it; it is then on until you switch it off, and the switch is marked where you chose
  otherwise.
- *Keep a distance from the screen edges* under *Advanced settings*. Switched off, the status bar,
  its cards and the panel go right up to the edge of the screen, and a panel in full screen covers
  all of it apart from the taskbar. It is on until you switch it off, so Meerkat looks as before.
- For plugins: `IOverlayWidget.PrefersFullScreen` says that the page of a widget is best seen in full
  screen. It is what the switch starts with; the user decides. Contracts 2.7.

## [2.11.1] - 2026-12-13

### Added

- The author of a plugin can say what the plugin uses something for. Where Meerkat says that a plugin
  starts programs or reads your notes, the sentence of its author now stands below it, such as "Runs
  kubectl to list the pods": in the question before a plugin is installed and under *What Meerkat
  found*. What Meerkat found and the author did not declare is marked *not declared by the author*,
  and what the author declared and Meerkat did not find is listed as *declared, not seen in the
  code*. A plugin whose author declares nothing is shown as before. For authors: the description of
  a plugin gets an optional `<Capabilities>`. Nothing has to be declared, also not for the registry
  of Meerkat, whose check shows the declaration beside what it found; see
  [Saying what your plugin can do](https://dominique-boerner.github.io/meerkat/docs/plugins/publishing/#saying-what-your-plugin-can-do).
- Plugins can be kept up to date. *Keep plugins up to date* on the page *Plugins* is off until you
  switch it on; until then Meerkat asks no list unless you press a button, as before. Switched on,
  Meerkat reads the list at startup and once a day and fetches a later version of a plugin you
  installed from it, if that version can do no more than the one you have. It moves in when Meerkat
  restarts, and *Undo* takes it back until then. A version that can do more waits for you, and
  *Update* asks about it. A list you added takes part only where you switch that on in its row.
  A plugin you copied into the folder by hand is left alone.
- Before a plugin from the list is installed, Meerkat says what it can do. *Install* fetches the
  plugin and reads from its code, without running any of it, what it reaches for: your accounts,
  your machines over SSH, your notes, starting programs, native code, the network, files. Nothing
  is put in place before you say so. An update asks only when the new version can do more than the
  one you have. This holds for a plugin of any list, also one of your team.
- The settings say what an installed plugin can do. Its row under *Plugins* and the foot of the page
  of its widget name what needs your trust in a word each, such as *Reads all secrets* or *Starts
  programs*, and count the rest. *What Meerkat found* unfolds the types and members that told
  Meerkat so, and *Hide* folds them away again. A plugin whose code could not be read says so. One
  in which nothing needs your trust has no such line in its row; its page still offers *What
  Meerkat found*.
- Linux: a Meerkat that was unpacked from the archive of a release installs its updates itself, as
  on Windows. It takes the program out of the archive it downloaded, puts it in place of the one
  that runs and starts it. Where it may not write to its folder, it hands the archive over as
  described below; it does not ask for `sudo`.
- macOS: Meerkat installs its updates itself, as on Windows. It opens the disk image it downloaded,
  takes the app in it only if its signature is valid and from the same Developer ID team as the one
  that runs, puts it in place and starts it. Where it cannot write to the folder of the app, or
  installing fails, it hands the disk image over as described below.
- Linux and macOS: Meerkat looks for new versions, as it does on Windows, and shows the hint, the dot
  on the tray icon and the release notes. It does not install the new version there; it downloads
  the archive or the disk image that fits your copy, verifies it, and puts it into your folder for
  downloads. *Show the download* in the panel and on the *About* page brings you to it. Until now
  the *About* page said there that only the single-file releases can update themselves, and a new
  release was never mentioned.
- For authors of plugins: a pull request that adds or changes an entry of the registry gets a
  report on the download the entry names, as a comment. It says whether the file is what the entry
  says, what is in it, what the plugin can do, where it is from, and whether Meerkat loads it; see
  `registry/README.md`.
- A pin on the status bar, beside the gear, says whether Meerkat stays in front of other windows.
  Click it and other windows can cover the status bar and the panel; click it again and both are
  kept in front, as they were until now. The same switch is in the settings under *General*, as
  *Keep Meerkat in front*. The action search and the quick note stay in front either way.
- The card below the status bar that counts the hints, *more hints – only in the panel*, can be put
  away like the other cards, with the cross that appears under the pointer. It returns when there
  is a hint it has not counted yet.
- The open panel can be moved: it has the handle of the status bar in its head, beside the gear.
  Drag it and the panel goes where the bar would, also onto another monitor, and the bar is there
  when the panel closes.
- Docker: this computer can be taken off the widget like a machine, with *Remove* in the settings,
  and added again with *+ Add a machine …*. A computer without Docker then reports no error, and
  the widget shows the other machines only.
- For plugins: what a page of the settings is built from is part of the contracts, so a section a
  widget draws itself looks like the options Meerkat draws. `Settings.SettingRow` is the row, and
  the theme has `Overlay.Switch`, `Overlay.LinkButton`, `Overlay.Fold`, `Overlay.Card`,
  `Overlay.SettingsCard`, `Overlay.CardSurface` and `Overlay.FieldSurface`. Contracts 2.6.

### Fixed

- Windows: a `Meerkat.dll` beside `Meerkat.exe` no longer switches updates off. Such a file is left
  where a build from the source was once copied into the folder; Meerkat then said "Updates are
  unavailable in this build" and never looked for a new version. Whether Meerkat can update itself
  is now asked of the program and not of its folder, and the setup removes such a file.
- Meerkat no longer ends right after it was started, without a word, when it is asked for its
  `status` or told to `quit` again and again while it starts, as a script does that waits for it.
  Each of them took the place of the running Meerkat for a moment to see that it was free; a
  Meerkat that looked for its place at three such moments took itself for a second start and
  ended. They only look now.
- Git: a workflow run on GitHub that failed is no longer listed, and no longer turns the status
  red, once a later run of the same workflow took its place on the branch. With *Only runs I
  triggered* Meerkat did not see the run that someone else started afterwards, so a failure of
  yours stayed in the list although the branch had long been green again. And a workflow that was
  renamed counted as a new one, which left its last failure under the old name in the list.
- The status bar stays under the pointer when it is dragged onto a monitor that is scaled
  differently. It could end up more than a hundred pixels away from it, the further from the top
  left corner of that monitor it crossed, the more.

## [2.10.0] - 2026-12-11

### Added

- The status bar can be dragged onto another monitor (#258). Dragged by its handle over the edge of
  the screen, it goes on to the monitor the pointer is on. Where it is let go is the monitor Meerkat
  appears on from then on, and what *Monitor* in the settings shows.
- For plugins: an action and a list among the options of a widget, drawn by Meerkat like a switch
  or a choice, so that a plugin needs no section of its own for them (#261). A `WidgetActionOption`
  is something to press: a button such as "Test connection", which is busy while it runs and then
  says below it what it came to, or a link that opens a page in the browser. A `WidgetListOption` is
  a list the user edits by typing, such as ports to watch: rows of one or two texts with *Remove*,
  a row that adds an entry and says what is wrong with one, and *Undo* after one was removed. This
  is the contracts 2.5.
- A gear on the status bar, beside the handle that moves it: it shows while the pointer is on the bar
  and opens the settings with one click.
- A page *Accounts* in the settings, for sign-in details: they are entered there once, with a name,
  and the secret is kept in the keyring of your system. An account is one of four kinds: a token, a
  user name and password, an ID and secret, or a key file with up to two IDs. It can be renewed,
  renamed and removed there, and what uses it has the new details at once. The row of an account
  says who uses it, removing names who loses access, and an account whose secret the keyring no
  longer holds says so and is entered again in its row (#211).
- For plugins: accounts. A widget that signs in somewhere no longer asks for a token or a password:
  it describes a `WidgetAccountOption`, or shows the field `AccountInput` on a page it draws itself,
  with the `AccountKind` it needs, and the user chooses one of their accounts of that kind or adds
  one on the spot. The widget keeps which account it was given and reads its details through
  `IMeerkatApp.Accounts.Read` when it needs them, so what was renewed is the new one everywhere.
  For a key file the plugin names the IDs that go with it, such as "Issuer ID" and "Key ID", and
  which of them may be left empty. With
  `Uses` a plugin says which accounts it uses. Where a plugin asks, the field says that the plugin
  gets the details of the account that is chosen. It names the kind it asks for and what the account
  is needed for, says when the account that was chosen is gone, and where the keyring lost the
  secret of an account it opens the page *Accounts* at it (#211). This is the contracts 2.5.

- For plugins: a report can be made of sections. A widget names the parts of what it reports, such
  as the stages of a pipeline and the end of its logs, as `Sections` of the `WidgetReport`, each
  with an id and a title, and a plugin that reads the report can take only the ones it wants, or
  let its user choose. `Read` still returns all of it. This is the contracts 2.5.
- For plugins: the notes can be listed and searched. `IMeerkatApp.Notes.ListNotes` names every note
  with its folder, its file and when it last changed, and `SearchNotes` the ones whose text holds
  what is searched for, as the search of the Notes widget finds them. A plugin that answers
  questions can so find the notes that hold the answer, where it got only the one note the user
  chose it on before. Both work while the Notes widget runs. This is the contracts 2.5.

### Changed

- Status bar: folded, it has three states. *All good* in a quiet green while every widget is fine,
  instead of a grey count such as *✓ 4*. Only what is wrong while something is: the green is gone
  then, also for a warning. And *Nothing watched* beside a grey logo while no widget reports. Which
  widgets are fine is in the tip of *All good* and in the bar once the pointer is on it.
- The theme has `Overlay.SuccessSurface`, the green beside `Overlay.WarningSurface` and
  `Overlay.DangerSurface`, for plugins as well.
- Status bar: the gear and the handle at its end are always to be seen, faint until the pointer is
  on the bar. Until now they showed only then, and the room kept for them looked like a bar that
  ends too late.
- Git: what plugins read about a run that failed says more. It names why GitLab says a job failed,
  such as a script or a runner, and the step a job failed in on GitHub. Besides the end of a log it
  holds the lines further up that speak of an error, since the end is often only what was tidied
  up afterwards. A log that cannot be read no longer costs the logs of the other jobs: the report
  says of that job why its log is missing. The report is made of sections (`summary`, `stages`,
  `jobs`, `log`, `log-errors`), so that a plugin can take only some of them.
- The bar that scrolls a page of the settings can be taken hold of with the pointer: it grows wider
  once the pointer is on it, and no longer lies under the edge the window is resized by, which took
  the press on most of it.
- The Git widget signs in with an account instead of a token of its own: its settings have a field
  to choose one, and *New account …* adds one on the spot. The widget remembers which provider and
  server the account was chosen for and sends its token nowhere else. A token that is stored
  already becomes an account named after the server, so nothing has to be entered again (#211).
- A plugin list behind a sign-in uses an account too: *Choose account* in its row, and a field for
  the account where a list is added that asks for a sign-in. A token that is stored for a list
  becomes an account named "Plugin list (host)" (#211).

### Fixed

- Git: a GitLab pipeline that failed in a pipeline it started, a child pipeline or one in another
  project, shows the stage that started it as failed, and its link leads to that pipeline. Such a
  stage was missing before. What plugins read about the failure now holds the jobs of that pipeline
  with the end of their logs, where it said that GitLab names no job that failed; so *Why did it
  fail?* of the AI plugin has a log to go by. Where the other pipeline cannot be read, the report
  says so and why.

## [2.9.0] - 2026-12-10

### Added

- A light look (#227). General has a new card "Appearance" with the choice "Theme": dark as before,
  light, or as the system is. It applies to everything Meerkat shows.
- For plugins: the colours of the theme (`Overlay.Text`, `Overlay.Surface` and the others) exist for
  both looks. A view that names them with `DynamicResource` follows; one that uses `StaticResource` or
  colours of its own stays as it was written.
- Git: the sign-in has a link "Create a token …". It opens the page of GitLab or GitHub that makes a
  token, with the name and what the widget needs filled in, so nothing has to be looked up. The link
  that renews an expired token opens the same page.

### Changed

- macOS: shortcuts are named as the keyboard names its keys, ⌃⌥M where it said Ctrl+Alt+M: in the
  settings, the menu of the icon in the menu bar, the action search, the cards about a shortcut that
  is taken and the Notes page. The keys are the same, and the settings file keeps its names. The menu
  ends with *Quit Meerkat*, and the settings speak of the icon in the menu bar where they said tray icon.
- The dark colours are a little different: the accent is lighter, and green, red and yellow are clearer.
- The switches of the settings slide to their other end instead of jumping there. Where the system
  asks for no motion, they jump as before.

## [2.8.0] - 2026-12-09

### Changed

- The status bar is shorter: it names only what is not fine and counts the rest in one chip, such
  as *✓ 4*. With the pointer on the bar it shows every source with its figures, and folds again a
  moment after the pointer left. Errors stand first, then warnings. A source that turns to an error
  moves out of the count into its own chip, and its dot beats once. Nothing moves where the system
  is set to show no animations. *Always show all sources* under *General › Advanced settings* keeps
  the bar as it was.
  - What a widget reports beside its status is part of its chip in the bar: the image scan of
    Docker shows there only while it has findings, as *Docker 33/33 · Images 29/31*. In the panel
    it keeps its tab.
  - The handle for moving the bar shows while the pointer is on the bar.
- The settings have a new look, and less on each page. Every setting is a row with a line that says
  what it does, where a tooltip had to be found before, and is set by a switch at its right.
  - *General* is down to what most people set. What few change, the opacity of the status bar and
    whether the bar shows, is folded away under *Advanced settings*. The fold says how many of its
    settings differ from what Meerkat starts with, also while it is closed, marks them with a dot,
    and sets them back with *Reset to defaults*.
  - The hotkeys have a page of their own, *Shortcuts*, with those of Meerkat, those of its widgets
    and, apart from them, those of the widgets plugins added. *General* names them and leads there.
  - *About* shows what a newer version brings in the card that offers it, and without a newer one
    what the version that runs brought, as headings and points. The channel is chosen
    between two buttons, and how updates are looked for is under *Advanced settings*.
  - The list of pages says how many machines and plugins there are and whether a widget is on, and
    leads to `settings.json` at its foot. The widgets plugins added stand under a heading of their
    own, *Plugins*, below those of Meerkat, where each had a mark before. A widget is switched on
    and off by a switch at the head of its page.
  - A machine is edited in its own row on *Machines*, and a new one is entered below the rows.
  - *Plugins* lists what is installed and what is offered as rows. *Install* fetches a plugin at
    once, where it asked first before: nothing of a plugin runs before Meerkat restarts, and until
    then *Undo* takes it back. Where it is fetched from is said at the button.
  - The settings page of a widget says below its title what it is for. The page of a widget a
    plugin added names the plugin at its foot, with its repository and its folder, and is where the
    plugin is removed.
  - The settings of *Docker* look like those of Meerkat. First the machines, as rows of a card:
    this computer with its scanner, the others with *Edit*, and *+ Add a machine …* as the last
    row. Below them, under *Image scan*, whether this computer is scanned and from which severity a
    vulnerability is reported. How often Docker is asked, when the scan runs, what it leaves out
    and the WSL distribution are under *Advanced settings*, and left out while they do not apply.
  - The settings of *Server* look the same: the machines as rows of a card, each with *Edit* for
    what is watched on it and from which fill level a disk is a warning, and *+ Add a machine …* as
    the last row. How often the machines are checked is under *Advanced settings*.
  - The settings of *Git* start with the sign-in as one row: the provider and how the connection
    went, with *Change* for the provider, the token and what a server behind Cloudflare Access
    needs. Below it the projects the widget shows, as rows with *Remove*, and *+ Add a project …*
    or *+ Add a repository …* for the others, with a search. Whether only your own runs are shown
    is under *Show*; the interval and a server of your own are under *Advanced settings*. An
    interval below 15 seconds is refused, where it was stored before and then not kept to.
  - The settings of *Services* are the list of what is watched, as rows of a card with *Edit* and
    *Remove*. *+ Add a service …* as the last row opens the form there, and the well-known services
    that are added with one click are offered in it, as *Popular*.
  - The settings of *Notes* show the folder of the notes first, then under *Tasks* what happens to
    completed tasks, chosen between *Archive* and *Delete*, and whether the tasks of the scratchpad
    are shown below the status bar.
  - What could not be stored is said above the page it was changed on. The line at the bottom of
    the window that said that nothing has to be saved is gone.
- macOS: Meerkat wakes the processor less often, which spares the battery. Where the pointer is, to let
  clicks beside the bar and the panel through, is asked ten times a second instead of forty while the
  pointer is away from every window of Meerkat, and as often as before near one.

### Added

- The icon of Meerkat tells that something is broken, for as long as it is: the tray icon carries a
  red dot, and the icon in the menu bar of macOS turns red. It follows the chips of the status bar,
  so a card that was put away does not end it, and it tells so with the status bar switched on as
  with it switched off. Hidden, Meerkat tells nothing. The dot of a waiting update gives way to it.
- *About* leads to where a problem is reported and opens the log, and names the version, the system
  and the runtime in a line that *Copy* puts on the clipboard.
- For plugins: a widget can say what can be set about it, and Meerkat draws its settings page. It
  returns an `IWidgetSettings` from `Settings` with its options: a `WidgetToggleOption` is a switch,
  a `WidgetChoiceOption` one of a few answers, a `WidgetTextOption` a field whose value the widget
  may refuse with a reason. The page then looks like the pages of Meerkat: rows with a line that
  says what an option means, and what few change folded away under *Advanced settings*, which says
  how many of those options differ from their default and sets them back. What a list of options
  cannot say, such as a list of machines, the widget still draws itself, in a section above the
  options. A page a widget draws all by itself with `SettingsPage` works as before. This raises
  the contracts to 2.4; see [Settings](docs/building-widgets.md#settings).
- macOS: a release has a download for the Mac, a disk image for Apple silicon and one for Intel, see
  *On macOS* in the README. It is signed with the Developer ID certificate of the author and
  notarized by Apple, so macOS opens it without the detour a build of your own needs. As all
  releases are signed with the same certificate, macOS no longer asks for the keychain after each
  new version.
- macOS: a build of your own no longer makes the keychain ask after each, once it is signed with a
  certificate Apple issued, such as the Apple Development certificate of Xcode; see *On macOS* in
  the README. `build/Publish-MacOS.sh` refuses a certificate that Apple did not issue, with which the
  app would not start.
- For plugins: `IWidgetSettingsPage` and `SettingsPage`, with which a widget draws its whole
  settings page, are marked as obsolete. A page drawn that way is still shown. No widget of Meerkat
  uses it any more; describe what can be set through `Settings`, see
  [Settings](docs/building-widgets.md#settings).
- For plugins: a widget can say how wide the panel needs to be while its page is shown, with
  `IOverlayWidget.MinimumPanelWidth`: a page with a wide table asks for room. The panel is as wide
  as you set it or as the page needs, whichever is more, and follows the tab that is shown. On such
  a page, dragging the corner changes the width of the panel only once it is dragged beyond what
  the page needs. The width is read when the tab is chosen and when the panel is placed, not while
  a page changes. It is part of the contracts 2.4.

### Fixed

- A panel made nearly as wide or as high as the screen was cut off at one edge, without its border
  and its round corners there: its window asked for more room than the screen has.
- The status bar could not be moved once the tip of its handle had appeared: with the pointer
  resting on the six dots for a moment, the press that was to begin the move did not reach them.
  The handle has no tip any more; the cursor says that it moves the bar.

## [2.7.0] - 2026-12-08

### Changed

- SSH: Meerkat is stricter with what it starts and hands over. What it runs on a machine by itself,
  such as the checks of the Server widget and the commands of the Docker widget, no longer forwards
  the SSH agent, X11 or ports to that machine, whatever `~/.ssh/config` says for it; a terminal
  opened from Meerkat follows your configuration as before. A command that begins with a dash is run
  on the machine and no longer read by `ssh` as an option of its own. Windows: `ssh`, `wsl` and
  Windows Terminal are started from the folders of `PATH` only. Until now a file of that name in the
  folder of Meerkat or in the current folder came first.

### Added

- Notes can link to each other and to websites. `[[Plan]]` leads to the note with that title,
  wherever it lies, and `[[Plan|the plan]]` shows other words; a link to a note that is not there
  yet is shown muted and creates the note when it is clicked. `[text](https://…)` and an address on
  its own open in the browser. An address pasted over selected words makes them a link to it.
  When a note or a folder is renamed or moved in Meerkat, the links to it are written anew where
  they would lead elsewhere otherwise.
  While a link is typed, after `[[`, the notes that fit are offered, and one that is not there yet
  can be created from there.
  Below a note stand the notes that link to it, and a link shows how its note begins while the
  pointer is over it.
- Plugins: with `HostKeyPolicy.ReplaceChanged` a widget can ask the user whether a key that differs
  from the one that is trusted may take its place. The contracts are 2.3 with it.
- Notes: a line that starts with `>` is shown as a quote, set off by a bar and without the marker.
  Lines that follow each other are one quote.

### Fixed

- The lists of plugins stay open while a field for the address of a list or for an access token is
  there. Until now a click anywhere else closed them and took away what was typed, also a click
  in the window the address or the token was to be copied from.
- Notes: a symbolic link in the folder of the notes is no longer a note. Until now it was listed as
  one, an edit changed the file it led to, also one outside the folder, and on macOS *Open in the
  default editor* ran the program it led to. On macOS a folder whose name ends in `.app` is no longer
  listed either: *Open in file manager* started it as an app instead of showing it. Both took somebody
  else who was able to put files into the folder, as on a network share or in a folder that is
  synchronized.
- Windows: where Meerkat lies in a folder only administrators may change, the program that Windows
  starts with administrator rights to install an update no longer installs the file it is told to.
  It looks for the download itself and installs only an archive that the list of checksums names
  for a later version, with that list signed by the key of Meerkat. Until now any program of yours
  was able to start it with a file of its own, and Windows asked for administrator rights the same
  way as for an update. For this the download is kept as it was published until it is installed,
  and the account that confirms has to be the one Meerkat runs under: with the name and password
  of another account, sign in with that account and update Meerkat from there.
- Linux: another user of the same computer can no longer add lines of their own to what Meerkat
  stores in `known_hosts` when you trust the key of a machine. Meerkat keeps the key it shows you in
  a folder only you can write to, and stores it for that machine alone.
- Server: *Trust new key* for a machine whose key has changed no longer takes the key that was trusted
  out of `known_hosts` before you answered. The question now says that the key takes the place of one
  that was trusted, and the old one goes only when you confirm: with *Do not trust* everything stays
  as it was.
- The password of a machine is handed to that machine only. Where `~/.ssh/config` sends the
  connection through another host, as `ProxyJump` does, that host got the password as well when it
  asked for one. A machine that words the question for the password itself is answered only where
  `ssh` says whom the question is from, which OpenSSH does from 8.5 on.

## [2.6.0] - 2026-12-08

### Added

- A list of plugins a team keeps for itself can lie behind a sign-in. Where the address of a list
  wants one, *Add list* on the page *Plugins* shows a field for an access token, and the token of a
  list is changed or removed in its row. Meerkat keeps it in the secret store of the system and
  sends it to the host of that list only, to read the list and to fetch its plugins from there.
  What an address has to take is in [Building widgets](docs/building-widgets.md#a-list-behind-a-sign-in).

### Fixed

- Linux and macOS: opening a note in its editor no longer runs it when the file has the executable bit,
  as files on a network share or on a drive of another system often have.
- The panel shows the pages of the widgets again after the widget whose tab was selected has been
  switched off in the settings. Until now every page stayed empty from then on, also once the widget
  was switched on again. The same happened after a widget that could not start was started again, and
  a widget of a plugin that has no head took the head from all others.

## [2.5.0] - 2026-12-07

### Added

- A team can read a list of plugins of its own next to the one of Meerkat: on the page
  *Plugins*, a click on *from Meerkat plugin list* shows the lists, and *Add list* takes the `https`
  address of a `PluginList.xml`. Meerkat says what it found there before the list is added. Each
  card then says which list it is from, a list can be switched off, and a plugin that two lists
  name is the one of the list of Meerkat. The list has to be readable without signing in. How to build one is in
  [Building widgets](docs/building-widgets.md#a-list-of-your-own).
- macOS: Meerkat shows the notifications of macOS, so the status bar can be switched off on a Mac as
  well.
- macOS: a click on the icon of Meerkat in the menu bar opens the panel right below it, and a right
  click shows the menu. Until now every click showed the menu.
- The status bar can be switched off, under *General* with *Show the status bar*. Meerkat keeps
  running and the widgets keep checking: what would appear as a new card below the bar is told by a
  desktop notification instead, and the panel opens with its hotkey or from the tray icon. Hiding
  Meerkat stays what it was: everything gone and paused.
- Meerkat runs on macOS, on Apple silicon and on Intel. There is no download for it yet: the app is
  built on the Mac with `./build/Publish-MacOS.sh`, see *On macOS* in the README. Shortcuts need no
  permission there, secrets are kept in the keychain, deleted notes go to the trash of the Finder,
  and a plugin can name `macos` among the systems it runs on. Hiding Meerkat from screen sharing is
  not offered on a Mac, as macOS no longer keeps windows out of what is shared.
- Notes: a list keeps its levels. An item that is indented further than the one above it is shown one
  level in, up to four levels. While editing, `Tab` moves a list item one level in and `Shift+Tab` one
  out; elsewhere they go to the next and the previous block as before.

### Fixed

- Linux: the dialog that asks for a file or a folder no longer opens behind the windows of Meerkat. It
  is the GTK dialog now, also on KDE; where GTK 3 is not installed, the dialog of the desktop is still
  asked.
- Linux: KDE Plasma no longer asks at every start to set up the keyboard shortcuts. Meerkat first
  asked for its own shortcuts only and a moment later for those of the widgets too, and Plasma
  forgot the latter in between.
- With more widgets than fit into one row, the tabs of the panel go on in a second row, and a third if
  need be. Until now the ones that did not fit disappeared under the buttons of the panel and could not
  be reached.
- Windows of Meerkat are placed by the scale the desktop positions windows with, not by the one it
  draws with. The two are the same on Windows and Linux, so nothing changes there.

## [2.4.1] - 2026-12-06

### Changed

- The panel moves more smoothly. It is pulled open and shut as by a spring, in step with the pictures
  the screen shows, so pressing `Ctrl+Alt+M` again while it is still on its way turns it round where
  it is instead of starting anew. The buttons and tabs of its head and its page come in one after the
  other, each with a small movement of its own, and the meerkat stretches as it gets up.
- The mark of the selected tab travels to the tab you choose instead of going out on one and on at
  the other: its front edge runs ahead and its back edge follows, so it stretches on the way.

## [2.4.0] - 2026-12-06

### Changed

- The status bar and the panel are one thing now. With `Ctrl+Alt+M` or a click the bar grows into the
  panel and, when you close it, shrinks back into the bar; nothing slides in from the side of the
  screen any more. The chips of the bar are the tabs of the panel, followed by the tabs of the
  widgets that report no status, such as Notes, so a click on a chip opens the panel on the page of
  that widget. The panel grows from wherever the bar is towards the middle of the screen, and its
  head with the tabs stays where the bar was: at the top of a panel that grows down, at the bottom
  of one that grows up. The meerkat of the logo stands up and opens its eye while the panel is open.
- The panel floats instead of filling the right edge of the screen. Dragging the corner that faces
  the middle of the screen changes its width and its height, a double click there gives it its
  usual size again. While the panel is open, the cards below the bar are hidden with the bar.

### Removed

- The line "2 need attention" in the head of the panel: the chips there say it.

## [2.3.0] - 2026-12-06

### Added

- Plugins: a plugin can write notes through `IMeerkatApp`: `app.Notes.AddQuickNote(…)` adds a line to
  the quick notes of the scratchpad, as the hotkey does, and `app.Notes.CreateNote(…)` creates a
  note, in a folder if one is named, without ever replacing one that is there. The contracts are 2.2
  with it. The Notes widget writes them while it runs: a quick note is taken as it is, so a leading
  dash makes no task of it, and a new note leaves the page on the note that was open.

## [2.2.0] - 2026-12-06

### Added

- Downloads for Linux: a release has two archives for Linux, x64, next to those for Windows,
  `Meerkat-<version>-linux-x64.tar.gz` and one that brings its runtime. Until now Meerkat had to be
  built from its source there. It does not update itself on Linux yet.
- Git widget: every row has a menu, behind a *⋯* that appears under the pointer and behind a right
  click. It opens the row in the browser, copies its link and, for a pipeline that failed, opens the
  log of the job.

### Changed

- Git widget: a click anywhere on a row opens it in the browser; the *Open* link at the end of a row
  is gone.
- Git widget: what plugins offer on a failed run is listed in the menu of the run, under the name of
  the plugin, instead of as buttons in the row. While a plugin is at work the run says so, and the
  answer is shown below the run as before.
- Git widget: the card of a failed pipeline has no buttons of its own any more. *Open job log* and
  *Retry* are in its menu, behind the *⋯* and a right click, with everything else that can be done
  with the run.

### Removed

- The switch *Share with other widgets* on the page of a widget. What a widget reports can be read
  by the plugins you installed, and what they offer on a report is there right away; until now
  nothing of a plugin showed up in the Git widget before the switch was found and set. A plugin runs
  with your rights in any case, so the switch kept little from it: install only plugins you trust.
  For plugins: `WidgetReportSource.IsShared` is always true now.

## [2.1.0] - 2026-12-06

### Added

- Plugins: actions for a machine are added through `IMeerkatApp`, as `app.Machines.Actions.Add(new
  MachineAction { … })`, like everything else a plugin adds to Meerkat. A plugin without a widget can
  offer them that way. The contracts are 2.1 with it. `IOverlayWidget.GetMachineActions` and
  `IWidgetMachineActions` of the contracts 2.0 still work and are marked as obsolete; what they offer
  and what was added the new way is one list.
- Server: the card of a machine has a menu, behind its button and behind a right click. It checks the
  machine, opens a terminal, leads to the entry of the machine in the settings and removes the
  machine, and it lists what plugins added for machines. An action that has something chosen or asks
  first does so in the menu, which also says how the action ended. The card of a machine that does
  not answer shows what a plugin offers to bring it back, such as waking it, as a button. Actions of
  plugins that name a label for it are found in the action search.
- Settings: the window can be made larger, by dragging its right or lower edge or the corner between
  them. Meerkat remembers the size. It does not get smaller than it was so far.
- A running Meerkat can also be told `meerkat visibility`, `meerkat capture-note` and
  `meerkat capture-task`, to show or hide it and to open the windows for a quick note and a new task.
  On Linux the entry in the start menu offers them, so that each can be given a keyboard shortcut.
- Server: a machine can be marked as one that may be switched off, with a tick in its details in the
  settings. While nothing answers at its address it is shown grey as off instead of raising an error;
  the status bar still counts it among the watched machines that are not online, without changing its
  color. Refused sign-ins, changed host keys and problems of a running machine are reported as before.
- Git widget: servers behind Cloudflare Access. Under *Behind Cloudflare Access* in the Git settings,
  a connection can be given the client ID and client secret of a service token, which are then sent
  along with every request to its server. The secret is kept where the access token is and belongs to
  the host and port it was entered for. When Access turns a request away, the widget says so.

### Fixed

- Settings: the version of Meerkat and everything about updates are back, on a page of their own,
  *About*: looking for an update, downloading and installing it, its release notes, and whether
  Meerkat looks for updates by itself, downloads them in the background and takes pre-releases.
  2.0.0 had lost them with the move to Avalonia; the settings themselves were kept. The dot for a
  pending update is on the entry of that page.
- Settings: *Hide Meerkat from screen sharing and recordings* is back on the page *General*. 2.0.0
  had lost the tick with the move to Avalonia; a choice made before was kept and went on applying,
  but could only be changed in `settings.json`.

## [2.0.0] - 2026-12-05

### Changed

- **Breaking, for plugins:** the contracts are version 2.0.0 and build on Avalonia instead of WPF, so
  one plugin can run on Windows and on Linux. A widget hands out an `Avalonia.Controls.Control` as its
  view, its header and its settings page, and targets `net10.0`. A plugin built against 1.x is not
  loaded; the settings say that it has to be rebuilt.
- The user interface is built on Avalonia instead of WPF. Every window is there and does what it did
  in 1.19. Meerkat also builds and runs on Linux from source; the downloads of a release are for
  Windows.

### Added

- A running Meerkat can be told what to do by starting it again with a command: `Meerkat.exe toggle`
  opens or closes the panel, `search` opens the action search, `quit` ends Meerkat, and `status` tells
  what Meerkat shows. That is for scripts and for desktops without global shortcuts; the answer of
  `status` is only seen where the output is redirected.
- Contracts: `IPowerStatus` tells a widget whether the computer runs on battery.
- `docs/moving-plugins-to-2.md` says what a plugin built against 1.x has to change.
- A plugin can say what it is: a file `<Id>.xml` next to its assembly, in the form of an entry of the
  registry, gives it a name, an author and a description. Meerkat reads it from the folder of the
  plugin and asks nobody. The template for plugins and the sample bring one.
- The settings have a page *Plugins*. It shows the plugins that are installed, which stood under
  *General*, as cards: what a plugin calls itself, its version, whether it is in use, and what went
  wrong, with the way to its settings, its folder, its repository and the log. Below them it shows
  what others built, from the registry: who wrote a plugin, what it does, where it runs and whether
  it fits this Meerkat, with a link to its repository. That list can be searched. It is read from the
  website of Meerkat when you ask for it, and not before, and what was read is kept for the next time.
- A plugin that the list offers with a download is installed from the page *Plugins*, and updated
  once the list names a later version. Meerkat asks first, fetches the zip, and installs it only if
  it has the SHA-256 the list names; it moves in when Meerkat starts the next time, and until then
  the installation can be taken back.
- Plugins: the template brings a workflow for GitHub that publishes the plugin as a release when a
  tag such as `v1.0.0` is pushed: the zip Meerkat installs, and what an entry of the registry has to
  name for it. The sample plugin of this repository is published the same way, and the list offers
  it to be installed.
- A plugin can be switched off and removed on the page *Plugins*. Meerkat does not load a plugin that
  is switched off, and deletes the folder of one that was removed, when it starts the next time; the
  page offers to restart. Only plugins in the folder of the user can be removed.
- In the navigation of the settings a line sets the widgets apart from the pages of Meerkat, and a
  widget that a plugin added says so.
- An entry of the registry may name the version of the plugin and what to fetch to install it: the
  address of a zip and its SHA-256.
- A registry of plugins in the repository of Meerkat: one file for each plugin its author wants listed,
  with where it runs and the contracts it is built against, and one list of them all on the website.
  It names plugins and links to them; nothing is installed from it. *Getting listed* in
  `docs/building-widgets.md` says how a plugin gets on it.
- Contracts: the theme of the shell for Avalonia, with the keys it had before. What was a named style
  is a control theme: `Theme="{DynamicResource Overlay.IconButton}"`. New is `Overlay.UiFont`.
- Contracts: an icon font of their own, built from Fluent UI System Icons, so icons look the same on
  Windows and on Linux. It has the icons Meerkat uses at the code points of Segoe Fluent Icons.
- Contracts: a widget can offer actions for a machine with `IOverlayWidget.GetMachineActions`, such as
  restarting a service on it or switching it on. A widget that shows machines reads what the others
  offer with `IWidgetMachineActions` and shows it with the machine.

## [1.19.0] - 2026-12-05

### Changed

- A hotkey another program holds, or a plugin that does not work, is now told by a card below the
  status bar instead of a balloon at the tray icon. The card stays until the reason is gone, can be put
  away like those of the widgets, and opens the settings when clicked.

## [1.18.0] - 2026-12-04

### Added

- Notes widget: notes can be sorted into folders, and folders into folders. A folder is a subfolder of
  the folder with the notes, so other tools see the same order. Click a folder to show or hide what is
  in it; the buttons above the list add a note or a folder and close all folders at once. The menu of a folder, behind *⋯* or a right click, adds a note or a
  subfolder, renames it, opens it in Explorer, moves it or deletes it; a folder that is not empty asks
  first and goes to the recycle bin with what is in it. Drag a note or a folder onto a folder to move
  it there, next to a note to sort it in where that note is, or beside the list to bring it back to
  the top level; a closed folder opens when something is held over it. The folders a note is in are
  shown next to its title.
- Notes widget: the search marks what it found in the title and in the line of the note, and says
  which folder the note is in.
- Notes widget: a right click on a note, or *⋯*, moves it to a folder or to the recycle bin without
  opening it.
- Notes widget: the list of the notes can be made wider or narrower by dragging the line between it
  and the note. The width is remembered; a double click on the line puts it back.

- Plugins can extend Meerkat without adding a widget. Under *Plugins*, the settings say for every
  plugin what it added.
- A widget can let plugins read what it reports and shows the actions they offer on it. Nothing is
  shared until you allow it: a widget that has something to share shows *Share with other widgets*
  on its page of the settings, switched off at first, and says there what it would share.
- Git widget: shares its pipelines or workflow runs when allowed, and for one that failed its stages
  and the last lines of the log of the jobs that failed. The log is fetched when a plugin asks for
  it, and what looks like a token or a password in it is replaced by `[hidden]`.
- Git widget: a pipeline or scheduled run that failed shows a button for every action a plugin
  offers on it, such as *Why?*, and below the run what the plugin said, until you dismiss it. The
  buttons only appear while the widget may share, and nothing is handed over before you press one.
- Notes widget: plugins can add entries to the menu of a note. They stand in a part of their own,
  name the plugin as their tooltip, and say at the top right of the page how it went.
- Plugins: `IMeerkatApp` is where a plugin adds to what Meerkat and its widgets show; a widget asks
  for it in its constructor, and a class that implements `IMeerkatPlugin` gets it without being a
  widget. `IOverlayWidget.ReportsDescription` and `Reports` offer reports, each with a `Kind`;
  `IMeerkatApp.Reports` reads them, takes actions on them as `Contribution<WidgetReportContext>`
  and hands them to the widget that reports, which shows the buttons and what an action said. With
  them the contracts for widgets are at version 1.5; a plugin that uses them needs this version of
  Meerkat, and a plugin built against an earlier version works as before.
- Plugins: `IMeerkatApp.Notes.NoteMenu` takes entries for the menu of a note in the Notes widget as
  `Contribution<NoteContext>`, with the title, the folders and the file of the note.

### Changed

- Notes widget: subfolders of the folder with the notes, which were ignored so far, now show up as
  folders with the notes in them. Hidden folders and those starting with a dot, such as `.git` or
  `.obsidian`, stay out.
- Git widget: requests no longer follow a redirect to another server. The widget says where the server
  wanted to send it instead. Only the log of a job is still loaded from where the server keeps it, over
  `https` and without your token.
- Git widget: failures are no longer cut off. Every branch whose latest run failed is listed and
  counted, and every chosen project shows at least its newest run, so that the list can get longer
  than before. A failure of a branch that was deleted meanwhile does not come back this way.
- Git widget: a failed run of a branch that is merged into the default branch meanwhile no longer
  counts or raises a card, and is not shared with other widgets as a failure. Where it is recent
  enough to be listed, it is shown grey as "failed · merged".
- Git widget: a failed run on a tag no longer counts once the same workflow succeeded on a newer tag. Where it
  is recent enough to be listed, it is shown grey as "failed · superseded".
- Git widget: finding out whether failed branches are merged or deleted takes a limited number of requests. What
  was found to be open is asked again after five minutes, and at most ten branches are asked about per refresh,
  so with many failures it can take a few refreshes until merged ones leave the list. The jobs of a failed run
  are read once, and again only after the run changed.

### Fixed

- Git widget: a failed scheduled run marks the *Schedules* tab, and the button of its card opens that
  tab. Schedules that are switched off no longer count in the status bar, raise no card and are not
  drawn as failed.
- Meerkat no longer forgets where the tab of a widget was, that the widget was switched off and what it
  may share while the widget is not there, such as that of a plugin that could not be loaded.

### Security

- A stored SSH password is now kept only for the address, port and user it was entered for. After
  changing one of them, on the *Machines* page or in the settings file, enter the password again.
- The SSH key of a machine that is not in `known_hosts` yet is no longer accepted unseen. Meerkat
  shows its fingerprint and connects only after you confirmed it, also after *Trust new key*. Machines
  that are already known are connected to as before.
- The updater can require releases to be signed. A version that carries the public key of the
  maintainer installs an update only if its checksums are signed with the matching private key. This
  version carries that key: an update to a later version is installed only if it is signed.

## [1.17.0] - 2026-12-01

### Added

- Plugins: a template creates a plugin that is ready to be built and tried. Install it once with
  `dotnet new install DominiqueBoerner.Meerkat.Templates`; `dotnet new meerkat-plugin -n Acme.Deploys`
  then creates the project with a first widget and its page, and `dotnet build -t:InstallPlugin`
  copies it to where Meerkat looks for plugins.

## [1.16.0] - 2026-11-30

### Added

- Plugins: `IOverlayCommands.OpenMachines` opens the settings on the *Machines* page, for a widget
  that needs a machine before it can do anything. With it the contracts for widgets are at
  version 1.4; a plugin that calls it needs this version of Meerkat.

### Fixed

- Switching "Hide Meerkat from screen sharing and recordings" on and off again left empty white
  windows named "Hidden Window" on the screen that could not be closed. Meerkat no longer touches
  windows that are not shown.
- Docker, Server: as long as no machine was entered, the settings said to add one with
  "+ Machine", which is switched off then. They now say that a machine is entered on the *Machines*
  page first, and a link opens that page.
- Docker: "Connect and check" in the settings only said that an unexpected error occurred when a
  machine could not even be connected to, as with a password that is not stored. It now says why.
- A machine without a name whose address has spaces around it in the settings file was shown with
  those spaces.
- Docker: a container on another machine could still be started or stopped from the action search
  if it was chosen there just before that machine was set to read-only. It is refused now.

## [1.15.0] - 2026-11-30

### Changed

- Plugins: the packages a plugin is built against are published on nuget.org, so a project needs no
  more than a package reference. They are named `DominiqueBoerner.Meerkat.Abstractions` and
  `DominiqueBoerner.Meerkat.Ssh` now; the assemblies and namespaces keep their names, so plugins
  built before load as they did.
- Plugins: the contracts for widgets are at version 1.3. `WidgetAction.FindTargets` came with
  Meerkat 1.13 while they stayed at 1.2, so a plugin that used it was not refused by a Meerkat that
  lacks it. A plugin built against 1.3 needs this version of Meerkat.

## [1.14.0] - 2026-11-30

### Added

- Git: a *Schedules* tab lists the pipeline schedules of your GitLab projects with the result of
  their last run and when they run next. It shows them whoever owns them, and also when a later
  pipeline on the same branch has taken their place in the list of pipelines. On GitHub it lists the
  workflows that were started by their schedule. A scheduled run that failed is reported with a
  card. The tab only appears when there are schedules.

## [1.13.0] - 2026-11-29

### Added

- A switch on the *General* page of the settings hides Meerkat from screen sharing, recordings and
  screenshots: others do not see the status bar, the panel or any other window of Meerkat, plugins
  included, while you go on seeing all of it. It is off unless you switch it on and needs Windows 10
  version 2004 or later.

### Changed

- Action search: a text from a note is found right away, without choosing "Open note" first. The
  notes that hold what was typed are listed below the actions, with the line it was found in, and
  Enter opens the one selected. Plugins get the same for actions that set `WidgetAction.FindTargets`.

## [1.12.0] - 2026-11-29

### Added

- Docker: a container that crashes is reported with a card, with its exit code or that it ran out of
  memory, and marked on the page with buttons for its logs and to start it again. A container that
  was stopped on request, or that finished its work, is not reported.
- Cards offer what there is to do about them: start a crashed container or show its logs, run a
  failed pipeline again, check a server that does not answer or open a terminal on it, and open the
  status page of a disturbed service. The button shows when the pointer is on the card, and what it
  starts asks and answers the way the action search does.
- Action search: with several failed pipelines, "Run failed pipeline again" asks which one instead
  of taking the latest. New actions open the log of a failed pipeline, at the job that failed where
  the provider tells it, and check all services at once.
- Notes: a search on the page shows the line a text was found in, also for the scratchpad, and
  "Open note" in the action search finds notes by their text as well as by their title.
- Widgets, plugins included, name the action of an alert in `WidgetAlert.Action` and find further
  targets of an action for what was typed in `WidgetAction.FindTargets`; the contracts for widgets
  are at version 1.2.
- Releases state where they come from: GitHub attests that each download was built by the release
  workflow from the tagged commit, which `gh attestation verify` checks, and a release lists the
  packages Meerkat is made of in `Meerkat-<version>-sbom.cdx.json`.

## [1.11.0] - 2026-11-29

### Added

- A setup, `Meerkat-<version>-win-x64-setup.exe`, next to the archives. It installs for the current
  user without administrator rights, adds Meerkat to the Start menu and can be removed under
  *Installed apps*. An installed Meerkat keeps updating itself and corrects the version Windows
  lists for it.

## [1.10.0] - 2026-11-28

### Added

- Action search: `Ctrl+Alt+A` opens a search field above any window that finds what the widgets can
  do and does it without the panel. Actions that apply to one of several things ask for it in a
  second step; those that others would notice ask before they run. The search says how an action
  went, and leads to the page of its widget when it failed. Text that matches no action can be
  saved as a quick note.
- Actions to start with: start, stop and restart a container, show its logs and scan the images; open
  the latest pipeline, run a failed one again and open the reviews waiting for you; open a terminal
  on a server and check all servers; open the status page of a service; the notes; and the panel,
  the status display, the cards and the settings of Meerkat itself.
- Widgets, plugins included, add actions of their own; the contracts for widgets are at version 1.1.

## [1.9.0] - 2026-11-28

### Added

- Plugins: Meerkat loads widgets that are not part of it from folders below
  `%LocalAppData%\Meerkat\plugins`, or below `plugins` next to `Meerkat.exe`. A plugin is built
  against the packages `Meerkat.Abstractions` and `Meerkat.Ssh`, which now come with every release,
  and may bring libraries of its own. The *General* page of the settings lists the plugins that were
  found, says why if one does not work, and opens the folder. Plugins run with all rights of the
  user, so only install those you trust.

### Changed

- The contracts for widgets have a version of their own, starting at 1.0, which decides whether a
  plugin fits this Meerkat.

## [1.8.0] - 2026-11-28

### Added

- The cards below the status bar can be put away: with the cross that takes the place of the age
  under the pointer, or through the menu of a right click, which also mutes a card for an hour or
  until tomorrow. A card that was put away stays away, also across
  restarts, until its alert is over or has something new to say.
- The chip of a problem whose cards were put away keeps its colour but turns into an outline: filled
  means news, outlined means known.
- Widgets can give an alert an icon of its own.

### Changed

- The *Security* tab of the Docker page groups the images the way the *Containers* tab groups the
  containers: one section per system, with a heading that folds it up and tells how its images are
  doing. Systems whose images are not scanned are listed too and say so.
- The *Security* tab no longer repeats the reported vulnerabilities in banners above the images, nor
  the advice to pull a newer image under each of them. What is reported shows in the status bar and
  in the counts; the list of the selected image has the details.
- A card shows a symbol for what it is about, such as a shield for vulnerabilities, in the colour of
  its severity, instead of a cross that looked like a button to close it.

## [1.7.1] - 2026-11-28

### Fixed

- Meerkat can update itself in a folder only administrators may change, such as `C:\Program Files`:
  Windows asks for administrator rights when the update is installed. Before, the update failed there.

## [1.7.0] - 2026-11-28

### Added

- The Docker widget scans the images of your containers for known vulnerabilities with Trivy. A new
  *Security* tab lists the images with their critical and high findings and, for a selected image,
  what to update to which version. Critical vulnerabilities are reported in the status bar with the
  affected images and, where it can be told, the base image that causes them. Images are scanned
  once a day and whenever a new one appears, on this computer and on any other machine you switch
  it on for.
- Trivy can be installed from Meerkat where it is missing: into the home directory of the user
  Meerkat works as, without root rights and checked against a checksum.
- Vulnerabilities can be ignored and restored, and the settings choose from which severity on they
  are reported, when the daily scan runs and whether those without a fix are shown.
- Widgets can add further entries to the status bar besides their main one.
- A *Machines* page in the settings, where other machines are entered once for all widgets. The
  Docker and Server pages only choose what a machine is used for. Hosts entered before are moved
  there on the first start; a host both widgets knew becomes one machine. An older version of
  Meerkat does not find them there, so they would have to be entered again after going back to one.
- *Open settings.json* in the settings window opens the settings file, and Meerkat takes over what
  is saved in it right away.

### Changed

- Settings are stored and applied the moment they are changed; the Save and Cancel buttons are gone.
- The settings have half as many pages: *General* now holds hotkeys and updates as well, and each
  widget is switched on and off on its own page, which replaces the *Widgets* page.
- Docker and Server ask for a pace instead of seconds: *Refresh* is fast, normal or economical, and
  other machines are asked less often on their own. Exact intervals and the number of log lines
  kept can still be set in the settings file.
- Explanations in the settings moved into tooltips of small info symbols.
- Widgets: a settings page stores its changes itself, so `IWidgetSettingsPage.Apply` is gone, and
  `IWidgetSettingsStore` announces settings that were changed from outside.

## [1.6.0] - 2026-11-27

### Added

- Services widget: watches external services such as GitHub, npm, Docker Hub or Maven Central by
  reading their status pages, and shows a disturbance with its incident, latest update and affected
  components. Any other address can be checked by its HTTP status or by a value in its JSON answer.
- The Docker widget shows the containers of other machines, reached over SSH, with figures and logs.
  Each machine gets its own section, which can be folded up, and is read-only unless starting and
  stopping is allowed for it.
- Meerkat can start when you sign in to Windows. Switch it on in the settings under *General*, the
  page formerly called *Appearance*.
- Widgets can mark a warning as prominent, which shows it as a yellow card in the status bar.
- The tabs of the panel can be dragged to change the order of the widgets, which the chips in the
  status bar follow.

### Changed

- Every widget page has the same kind of header in the same place, and headings, spacing and type
  sizes are the same across the pages.
- A widget that is switched off no longer offers a settings page or hotkeys; they return when it is
  switched on again.
- Notes can be written with the keyboard alone: `Ctrl+Enter` continues in a new block below, `Tab`,
  `Shift+Tab` and the arrow keys move between blocks, and after `Esc` the block stays selected so
  that `Enter` opens it again.

### Fixed

- The status bar is no longer cut off when many widgets report: it takes the room its chips need,
  and the cards widen with it.

## [1.5.0] - 2026-11-27

### Added

- Notes widget: notes as Markdown files, shown rendered and edited block by block. Its scratchpad
  collects tasks and quick notes, which you enter from anywhere with `Ctrl+Alt+T` and `Ctrl+Alt+N`.
  Completed tasks move to an archive note on the next day, and the tasks can be pinned below the
  status bar.
- Widgets can offer global hotkeys, which are listed and changed on the Hotkeys page, and can show a
  card below the status bar.

### Changed

- The status bar can be clicked: a click on the bar opens or closes the panel, a click on a card
  opens the panel on the page of the widget it belongs to. Clicking does not take the keyboard focus
  from the application you work in, and a slight highlight shows what can be clicked.
- The "Details" hint below the cards is gone. The hotkey is shown as a tooltip of the logo instead.
- The status bar can be dragged by a handle to any place on the screen. The place is stored relative
  to the screen size, and the cards open towards the middle of the screen: below or above the bar,
  to the left or to the right.

## [1.4.0] - 2026-11-27

### Added

- Server widget: monitors Linux machines over SSH with reachability, CPU history, load, memory, disk
  usage and systemd services. It uses the OpenSSH client of Windows, reports unreachable hosts and
  nearly full disks, and blocks a host whose key changed until the new key has been verified. Hosts
  sign in through the SSH agent, a key file or a password kept in the Windows Credential Manager.

### Changed

- The panel stays open when you click outside of it or switch to another window. It closes with
  `Esc`, the hotkey or its close button; the pin button is gone because it is no longer needed.

## [1.3.0] - 2026-11-27

### Changed

- New way of working with Meerkat: floating widgets are replaced by a small click-through status bar
  with one chip per widget and a side panel with the details, opened with `Ctrl+Alt+M`.
- The status bar shows errors as cards with their age and only counts warnings, so it stays out of
  the way while everything works.
- Widgets now report a status and alerts to the shell. The Docker widget warns about containers in a
  restart loop; the Git widget reports failed pipelines and waiting reviews.
- The log viewer of the Docker widget is part of its page in the panel again.
- The Git settings show the connection at a glance: a stored token is indicated by dots, the page
  connects on its own and lists all projects or repositories with a search field, and the token can
  be removed.
- Hotkeys are assigned by clicking a field and pressing the combination. Meerkat's own hotkeys are
  released while recording, so the current combinations can be pressed without triggering them.
- The panel can be made wider or narrower by dragging its left edge, which helps when reading logs.
  The width is remembered; double-clicking the edge restores the default.

### Removed

- Display and interactive mode, moving and resizing widgets, and the layouts stored per monitor.
  The hotkey for switching modes (`Ctrl+Alt+O`) is replaced by the hotkey for the panel.

## [1.2.0] - 2026-11-27

### Added

- Git widget for GitLab and GitHub: pipelines or workflow runs per branch, failed runs with their
  stages, job log and retry, and the merge or pull requests waiting for your review.
- Access tokens are stored in the Windows Credential Manager, not in the settings file.

## [1.1.0] - 2026-11-27

### Added

- Automatic updates: Meerkat checks GitHub for new releases at startup and once a day, downloads them
  in the background, verifies the published SHA-256 checksum and installs them on request or on exit.
- Update hint in the widget footer, an update card in interactive mode, a badge on the tray icon and
  an "Updates" page in the settings with release notes and a choice of release channel.

## [1.0.0] - 2026-11-27

### Added

- Overlay shell with display and interactive mode, global hotkeys, tray icon and per-monitor layouts.
- Docker widget for containers running in WSL with stats, actions and a live log viewer.
