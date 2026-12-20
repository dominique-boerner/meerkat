# The status bar and the panel

As long as everything works, Meerkat is one quiet line in the corner of the screen. It names what broke, grows into a panel with the details, and never takes the keyboard focus from the application you work in.

![The status bar names Git, counts three sources that are fine, and shows a card for a pipeline that failed](../images/status-bar-dark.png)

## Hotkeys

| Action | Default hotkey |
|---|---|
| Open or close the panel | `Ctrl+Alt+M` |
| Search actions | `Ctrl+Alt+A` |
| Hide or show Meerkat | `Ctrl+Alt+H` |
| Write a quick note | `Ctrl+Alt+N` |
| Add a task | `Ctrl+Alt+T` |

All of them are changed on the *Shortcuts* page of the settings.

## The status bar

- Click it to open or close the panel, or click a card to open the panel on the page it belongs to.
- Put away a card you have seen with the cross that appears under the pointer, or right-click it to
  mute it for an hour or until tomorrow. It stays away until its alert is over or has something new
  to say. The chip in the bar keeps its colour meanwhile, as an outline: filled means news, outlined
  means known.
- The card that counts what has no card of its own, such as *+2 more hints – only in the panel*, is
  put away with the same cross. It returns when there is a hint it has not counted yet.
- Drag it by the handle at its end to move it, for example away from the buttons of maximized
  windows. Its place is remembered relative to the screen, so it is the same on every monitor and
  resolution. Dragged over the edge of the screen, it goes on to the next monitor; where you let go
  of it is the monitor Meerkat appears on from then on, as if chosen in the settings.
- The gear beside the handle opens the settings. Like the handle, it is faint until the pointer is
  on the bar.
- The pin beside the gear says whether Meerkat stays in front of other windows. Click it to let
  them cover the status bar and the panel, and again to keep both in front. The hotkey for the
  panel brings Meerkat forward either way. The same switch is in the settings under *General*.

## The panel

- It stays open while you work in other windows, and closes when you press `Esc` inside it, press
  the hotkey again or use its close button.
- Drag it by the handle beside its gear to move it, as you drag the status bar by its handle: the
  panel is where the bar is, so the bar is there too when the panel closes. The panel goes on
  growing towards the middle of the screen, so it turns to the other side when it crosses the
  middle. Dragged over the edge of the screen, it goes on to the next monitor.
- Drag its tabs up or down to change the order of the widgets; the chips in the status bar follow.
- Drag its left edge to change the width, for example to read long log lines; a double-click on the
  edge restores the default.
- *Panel over the full height of the screen* under *Advanced settings* lets the panel reach from
  the top to the bottom, apart from the taskbar, on every page. It keeps its width, which is then
  all that dragging changes.
- The page of a widget can fill the screen: the panel then takes all of it apart from the taskbar,
  with its tabs where they are, and has no edge to drag. Another tab gets the size you chose again.
  A widget may suggest it; *Full screen* on the page of the widget in the settings switches it on or
  off.
- The status bar and the panel keep a little distance from the edges of the screen. *Keep a
  distance from the screen edges* under *Advanced settings* takes it away, so that both go right up
  to the edge.

Opening the panel and hiding Meerkat are also available from the tray icon.

## Everything the shell does

- *Status bar*: on top of other windows unless its pin is taken out. It names the widgets that report a problem, and nothing else while
  there is one. While every widget is fine it says *All good* in green, and *Nothing watched* beside
  a grey logo while no widget reports at all. With the pointer on it, it shows one chip per widget.
  *Always show all sources* in the settings keeps them all in view. A click opens the panel without taking the
  keyboard focus away from the application you work in
- Errors appear as cards below the status bar with their age; a click on a card opens the page of the
  widget that reported it. Warnings are only counted, so the bar stays small
- A card offers what there is to do about it, such as starting a crashed container or running a
  failed pipeline again; the button shows when the pointer is on the card
- *Panel*: the status bar grows into it, with a global hotkey or a click, and shrinks back into the
  bar when you close it. The chips of the bar are its tabs, so a click on a chip opens the page of
  that widget; it grows towards the middle of the screen from wherever the bar is, and stays open
  next to your work until you close it
- A second hotkey hides and shows Meerkat entirely; hidden widgets stop polling
- *Action search*: a third hotkey opens a search field above whatever you work in that finds what the
  widgets can do, such as restarting a container, running a failed pipeline again or opening a
  terminal on a server, and does it without the panel
- Tray icon with quick access to the panel, the settings and exit. It carries a red dot for as long
  as a widget reports an error, also while the status bar is switched off
- Per-monitor DPI aware; choose the monitor the status bar and the panel appear on
- A failing widget is suspended and can be restarted without affecting the shell or other widgets
- Updates itself from GitHub releases, with checksum verification and installation on request
- Takes further widgets as plugins: folders in a plugins folder, built without the source of Meerkat
- Plugins can also extend what is there instead of adding a widget: a widget can let them read what
  it reports and shows the actions they offer on it, such as finding the reason a run failed. A plugin can also add entries to
  the menu of a note
