# Universal Launcher

A small game library for Windows. Games are kept in **collections**, each with its own games, colour and picture. It grew out of a launcher
for PC ports of console games, and keeps what that one could do: bug notes with F8, save history, and moving games between drives.

Start **Universal Launcher.exe**. It needs the .NET 10 Desktop Runtime. Everything it keeps is in the folder `data` beside it.

## Collections

They are at the left. **New collection...** makes one, and **Edit this collection...** changes its name, colour, background picture and options:

- **Bug list**: ask what is wrong when a game marks a bug
- **Save history**: list the games' saves for the Emulator Save Manager
- **Folder with port.json games**: games in it that describe themselves show without being added

A collection can hold games from any number of folders and drives. Removing it, or taking a game out, never touches the game.

## Adding games

- **Add a game...**: pick its program, or a shortcut to it. A shortcut brings its arguments along, which is also how to add a DOS game that starts in DOSBox.
- **Scan a folder...**: takes each folder in it for a game, and ticks the likeliest program of each. Installers, patches, loose files and programs
  for DOS or 16-bit Windows are hidden, and **Show all programs** shows them. The ticks are a guess, so look through them.
- **From the Start menu...**: what is installed on this PC, wherever it is. Type to find a game.

**Edit...** on a game's page or with a right click changes its title, system, year, series, program, arguments, saves folder and box art.
Nothing is ever written in the folder of an added game.

DOS programs without DOSBox are not started yet. Add a shortcut or a `.bat` that starts them in DOSBox.

## Box art, notes and order

A cover comes from **LaunchBox** if it is on this PC and has one for exactly the same title, Windows covers first. **Box art from LaunchBox...** searches
all its covers, and **Change artwork...** takes any picture. A picture can also be dropped on a game's page. Without a cover the program's icon is shown.
LaunchBox is only read. If it is in an unusual place, the launcher asks where.

A click on a cover opens the game's page, with your own notes. **Sort by** is remembered for each collection. By name, the games of one series stand
together, in the order they first came out. Recently played counts from the first time a game ran while the launcher was open.

## Bugs

For collections with **Bug list** on, and games that mark bugs themselves when F8 is pressed (see "The game's part" below).

Press **F8** while playing. The game marks the bug as before (a picture and a note in its `logs\bugs`), then the launcher pauses the
game and asks what is wrong. Type it and press Enter to go on playing. Shift+Enter makes a new line. Esc leaves it for later, and
keeps anything already typed.

- The launcher has to be running for this. Closing its window while a game runs only hides it, and it ends with the game. Without the
  launcher, F8 still saves the mark, and you can describe it later in the **Bugs** tab.
- The **Bugs** tab shows all marks, newest first. The text can be changed there and is saved by itself.
- The text is stored in the mark's own `.txt`, under "What went wrong". There is no other database. Deleting the `.txt` and `.png`
  deletes the bug.
- Each bug has a **status**: New, Looking into it, Ready to retest, Fixed or Won't fix. Claude changes it while working on the bug, and you
  can change it at any time, such as to Fixed after a retest.
- **What Claude found** shows the findings. They are read-only there and never mixed with your text.

### Status and findings files

Both are optional UTF-8 files beside the mark, with the same name. For `bug-20261229-173956.txt`:

- `bug-20261229-173956.status` holds one line, exactly one of the five statuses. Without the file the bug is New. The launcher and Claude
  both write it, and the last change counts.
- `bug-20261229-173956.findings.md` holds the findings, shown as plain text. Only Claude writes it.

The launcher shows a change within a moment, also while it is open. Write straight into the file: replacing it by a
rename can be refused while the launcher reads it. Claude does not write in the mark's `.txt`.

### The game's part

The game's F8 has to write a `.txt` and a `.png` with the same name in `logs\bugs` beside its program. A line `What went wrong:` in the `.txt` is where
the text goes; without one it goes at the top. For an added game, `logs\bugs` has to exist when the launcher starts.

## Installs

The **Installs** tab shows where each game is, on what kind of drive, and its size. **Move...** puts a game somewhere else:

1. The folder is copied, and the copy is read back from the disk and compared with the original.
2. The launcher uses the copy from then on. The original is untouched.
3. When the copy plays well, **Delete the old copy...** frees the space. It refuses if something was saved in the old copy after the move.
   **Go back to the old copy** undoes the move instead.

- A disc image that is also in the main folder is one file with two names. Deleting the old copy frees its space only if the other name goes too.
- A game on a drive that is not connected stays in the list, with a note that it was not found. The launcher watches the games' bug
  folders, so close it before ejecting a drive.
- Only games with a `port.json` can be moved. Others were put where they are by their own setup, which wrote that down in Windows.

## Saves

For collections with **Save history** on, the launcher lists where each game's saves are in `%USERPROFILE%\.pc_ports\saves.json`, at the start and
after a change. The [Emulator Save Manager](https://github.com/DuranX2/emu-save-manager) shows them under **PC Ports**, with backups, earlier versions and sync.
For an added game, everything in its saves folder counts. `SaveManager` in `data\settings.json` is the path of another copy of that program to open.

## Games that describe themselves

A folder with a `port.json`, inside the folder set for the collection, is a game:

```json
{
  "title": "My Game",
  "system": "Xbox",
  "start": "game.exe",
  "note": "Shown on the page, and when the mouse is on the cover. Can be left out.",
  "picture": "screenshot.jpg",
  "box": "box.jpg"
}
```

`box` is the box art, in any shape, about 900 pixels high. `picture` is a screenshot: the backdrop of the game's page, and shown in place of
the box art when there is none.

`start` is the file Play opens. Paths count from the folder of the `port.json`. For two games in one folder, write a list: `[ {...}, {...} ]`.
Only needed when the game is unusual:

- `series` and `year`: for the order of the library, such as `"Killzone"` and `2004`, the year the game first came out. Without a
  series, the title is used
- `args`: arguments for `start`
- `folder`: where the game's programs are, if not beside `start`
- `bugs`: where F8 saves, if not `logs\bugs` in that folder
- `about`: text for the About page
- `saves`: the folder or file with the saves, for the Open saves button
- `saveFiles`: which files are saves, for the Emulator Save Manager, such as `["E/UDATA/*", "E/TDATA/*"]`. `*` also matches folders below.
  List only saves: the same folders often hold gigabytes of caches
- `saveRoot`: the folder `saveFiles` count from, if it is not `saves`
- `hardDisk`: what to expect from the game on a hard disk, shown before a move to one
- `install`: the whole folder of the game, if it is not the one with the `port.json`
- `parts`: only these folders inside `install` belong to the game, such as `["port", "game"]`
- `pause`: `false` if the game does not take being paused

## Coming from the Port Launcher

On the first start beside a folder `Port Launcher`, its games become the collection PC Ports, with notes, artwork, moved games, bugs and saves.
`"Universal Launcher.exe" --import "<folder of the Port Launcher>"` does the same from elsewhere. The Port Launcher is only read and still works,
but do not keep both open: each F8 would be asked about twice.

## Building

`build.cmd`, with the .NET SDK 10 or newer, puts the program in `app`. It is a WPF program in `src`. `--data <folder>` starts it with other data,
which is meant for tests. Every action is a normal button or list that can take the focus, so controller support can be added by turning controller
input into moving the focus and pressing.
