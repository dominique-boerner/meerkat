# Notes

The Notes widget keeps notes as plain Markdown files in a folder of yours, and a scratchpad that takes a task or a quick note on a hotkey, without leaving what you work on.

![The Notes page with the list of notes, and a note with tasks and a link to another note](../images/notes-dark.png)

## At a glance

- Notes as plain Markdown files in a folder of your choice, shown rendered and edited block by block
- Folders, as deep as you like, to sort the notes into: subfolders on disk, moved by dragging
- Links from one note to another, written as `[[Name]]`, and to websites; a click follows them
- A search over the titles and the text of all notes that shows the line it found, on the page and
  in the action search
- A scratchpad that collects tasks and quick notes; a global hotkey opens a small input field above
  whatever you are working on, so you never have to leave it to write something down
- Quick notes are stamped with the time and grouped by day; completed tasks are tidied up on the
  next day
- Optionally keeps the tasks in view below the status bar

## Notes and folders

Every note is a Markdown file in `Documents\Meerkat\Notes`; the folder can be changed in the
settings. The page in the panel shows a note rendered. Click a block to edit its Markdown, click
elsewhere or press `Esc` to finish; check boxes can be ticked directly. Changes are saved right away,
and changes made to the files by other programs show up on their own.

Notes can be sorted into folders, and folders into folders. A folder is a subfolder of the folder
with the notes, so it is the same order in every other tool; hidden folders and those starting with a
dot, such as `.git`, are left out. Click a folder in the list to show or hide what is in it; the
number next to it says how many notes it holds. The buttons above the list add a note or a folder at
the top level and close all folders at once. What a plugin added to the menu of a note stands in a
part of its own there; it gets the note you chose it on, and says at the top right of the page how it went. The menu of a folder, behind *⋯* or a right click, adds a note or a subfolder inside it, renames
it, opens it in Explorer, moves it or deletes it. A folder that is not empty asks first; it goes to the
recycle bin with everything in it. While a folder has the keyboard focus, `Ctrl+N` adds a note to it,
`F2` renames it and `Del` deletes it.

To move a note or a folder, drag it onto a folder, next to a note to sort it in where that note is, or
beside the list to bring it back to the top level. A closed folder opens when something is held over
it for a moment. *Move to* in the menu does the same without dragging. The order within a folder is
not yours to set: folders are listed by name, notes with the one changed last first.

Drag the line between the list and the note to give long names more room; the width is remembered,
and a double click on the line puts it back.

The folders a note is in are shown next to its title. The search looks through the notes of all
folders, marks what it found and says which folder the note is in.

## With the keyboard

The page can be used with the keyboard alone. While editing, `Ctrl+Enter` saves the block and starts
a new one right below it, `Tab` and `Shift+Tab` move to the next and the previous block, and so do the
arrow keys from the last and the first line. `Esc` ends the editing and leaves the block selected:
the arrow keys then move from block to block and `Enter` opens one again.

A list can have items below its items: one that is indented further than the item above it is shown
one level in, up to four levels, whether you indent with two spaces, four or a tab. On a list item,
`Tab` moves it one level in and `Shift+Tab` one out, with every item of a selection; where an item is
as far in or out as it can be, the two keys go on to the next and the previous block as elsewhere. A
task is checked on its own, whatever is below it.

## Links

A note can link to other notes and to websites, and a click on a link follows it instead of opening
the block:

- `[[Plan]]` leads to the note with that title, as in other tools that keep notes in a folder. The
  title is looked for next to the open note first and then in all folders, so the link keeps working
  when its note is moved; `[[Work/Plan]]` names the folders where two notes have the same title.
  `[[Plan|the plan]]` shows other words than the title. Hold the pointer over the link to see how
  the note begins, without opening it.
- A link to a note that is not there yet is shown muted with a dashed line. A click creates the note,
  next to the open one, so a note can be linked before it is written.
- `[the docs](https://example.org)` and an address on its own open in your browser, and are marked
  with an arrow because they leave Meerkat. Only `http` and `https` addresses are links.
- Type `[[` while editing and Meerkat offers the notes to link to, the ones changed last first. Keep
  typing to narrow them down, also by a few letters of a title or by a folder; the arrow keys choose,
  `Enter` or `Tab` writes the link and `Esc` closes the list. The last row creates a note with the
  title you typed, next to the open one, and links to it.
- Select words while editing and paste an address over them to make them a link to it.
- Rename or move a note or a folder in Meerkat, and the links to it are written anew in every note
  where they would lead nowhere or to another note otherwise. A link that names a note by its title
  alone finds a moved note by itself and stays as you wrote it. Files that are renamed in another
  program are not followed.
- Below a note stand the notes that link to it, each with the line that does; a click opens the note.
  Links in code are not counted.

## The scratchpad

The *scratchpad* is always there and cannot be deleted. It has two sections that Meerkat writes to:

- `Ctrl+Alt+T` opens an input field for a task, which is appended to **Tasks**.
- `Ctrl+Alt+N` opens the same field for a quick note, which goes on top of **Quick notes** with the
  time of day. Start the text with `[]` or `- ` to make it a task instead.

Press `Enter` to save and `Esc` to discard. Below those two sections the scratchpad is yours; Meerkat
never changes anything there. If you remove one of the headings, it is created again with the next
entry. Tasks you completed stay visible for the rest of the day and move to `archive.md` on the next
one, or are deleted if you prefer that.

The pin button of the scratchpad shows its tasks below the status bar; a click on them opens the scratchpad.

## What plugins can do with the notes

Plugins you installed can add to the notes and read them, while the widget runs:

- add an entry to the menu of a note, which gets the note you chose it on
- write a line to the quick notes of the scratchpad, or a note of its own; a note is never replaced
- list the notes and search them, and read their files, to answer a question from what you wrote
  down, for example. The archive of the scratchpad is not listed.

There is nothing to switch on for that in Meerkat: a plugin you installed has your rights. A plugin
that reads your notes should say so in its own settings and let you choose, as the AI plugin does;
what it reads may leave your computer.
