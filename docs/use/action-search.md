# The action search

One hotkey opens a search field above whatever you work in. It finds what the widgets can do, and does it without the panel.

![The action search asking which container to restart, with the containers of three machines](../images/action-search-dark.png)

`Ctrl+Alt+A` opens the action search above any window. Type a few letters of what you want to do;
they need not be a whole word. `↑` `↓` choose, `Enter` runs, `Esc` takes back one step and closes the
search from the first one.

- An action whose name ends in `…` asks in a second step what to apply it to, such as a container.
- Actions that change something cannot be chosen for machines that are read-only, and ask before
  they touch another machine.
- A success is said and the search closes; a failure stays and leads to the page of its widget.
- A text from a note finds the note right away: the notes that hold what you typed are listed below
  the actions with the line it was found in, and `Enter` opens the one selected.
- Text that matches no action and no note can be saved as a quick note with `Enter`.
- The actions used last are listed first while the field is empty.
- Among them: start, stop and restart a container and show its logs; run a failed pipeline again or
  open its log, with a choice of pipeline when several failed; open a terminal on a server; check all
  servers or all services at once; and open the status page of a service.

Every widget brings its own actions, plugins included. The hotkey is set on the *Shortcuts* page of the
settings.
