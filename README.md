# Universal Launcher

A small game library for Windows. Games are kept in **collections**, each with its own games, colour and picture. It can also
collect bug notes that games mark with F8, keep a save history, and move games between drives.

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
Nothing is written in the folder of an added game, unless you turn on **Keep my desktop resolution** for it (see below).

DOS programs without DOSBox are not started yet. Add a shortcut or a `.bat` that starts them in DOSBox.

## Finding a game

Type in the search box, or just start typing in the library. **Ctrl+F** goes to the box from anywhere, **Esc** empties it, and Enter goes to the games found.
It looks at title, series, system and year, and with LaunchBox on this PC also at genre, developer and publisher: `shooter`, `rpg` or `lucasarts`. It forgives how a title is written: `fear` finds F.E.A.R., `hexen 2` finds Hexen II, and `nolf` finds
No One Lives Forever. It searches the open collection, and says so if only another one has the game.

**Surprise me** opens the page of a random game, of those that are shown: search for `racing` first, and it picks a racing game.

## Expansions

Expansions can be stacked on their main game, so that they share one card. **Play** on a stack asks which one to start. A click on the cover opens the page,
where each of them can be chosen at the top, with its own notes, artwork and settings.

- **Stack expansions...** looks for them in the collection: games called "Game: More" beside "Game", and games in the folder of an older one of the same series.
  The ones installed together are ticked. Look through the list, since a sequel can be named like an expansion.
- **Put under another game...**, with a right click or on a game's page, does it for one game.
- **Give it its own card** on an expansion's page takes it out of the stack.

An expansion without artwork shows that of its main game. Searching for an expansion finds it by itself, ready to play. Nothing changes in the games' folders.

## Box art, notes and order

A cover comes from **LaunchBox** if it is on this PC and has one for exactly the same title, Windows covers first. **Box art from LaunchBox...** searches
all its covers, and **Change artwork...** takes any picture. A picture can also be dropped on the left side of a game's page. Without a cover the program's icon is shown.
LaunchBox is only read. If it is in an unusual place, the launcher asks where.

A click on a cover opens the game's page, with your own notes. **Sort by** is remembered for each collection. By name, the games of one series stand
together, in the order they first came out. Recently played and **Most played** count
while the launcher is open, and a game's page shows how long it was played. Closed while a game runs, the launcher only hides, and ends with the game.

## About the game

With **LaunchBox** on this PC, a game's page also shows its description, genre, makers, year, players and rating, from LaunchBox's own database, which is only read.
It goes by the title, and the year if there is one.

- **Wrong game?** chooses another entry, or none. **Find it in LaunchBox...** is there when nothing was found.
- **Show screenshots from LaunchBox** turns screenshots on for all games. They are downloaded from `images.launchbox-app.com` when a game's page is opened,
  and kept in `data\screenshots`. Nothing is downloaded before you press it. A click on one shows it large.

- **Add screenshots...** adds your own, for any game. They can also be dropped on the right side of the page. They stand first. To remove one, click it and press the button in the large view.
- **Write a description...** or **Edit description...** keeps your own text instead of LaunchBox's, and can go back to it. Neither needs LaunchBox.

## Keep my desktop resolution

Old games often switch the screen to a low resolution, which moves the windows and icons on the desktop. For games that come with the graphics wrapper
**dgVoodoo** (a `dgVoodoo.conf` beside the program), this switch on the game's page makes dgVoodoo enlarge the picture to the screen instead, in its own shape.
It is off for every game until you turn it on.

- It changes `Resolution` and `ScalingMode` in that `dgVoodoo.conf`, and counts from the next start of the game. Games in the same folder share it.
- Turning it off, or taking the game out of the launcher, puts the file back as it was. If you changed something else in it in between, that stays.
- While such a game is in front, the launcher keeps the desktop behind it black, since some games draw their films and first pictures small. Leave the launcher open for that.
- The launcher does not come with dgVoodoo, and games without it do not have the switch.

## Bugs

For collections with **Bug list** on, and games that mark bugs themselves when F8 is pressed (see "The game's part" below).

Press **F8** while playing. The game marks the bug (a picture and a note in its `logs\bugs`), then the launcher pauses the
game and asks what is wrong. Type it and press Enter to go on playing. Shift+Enter makes a new line. Esc leaves it for later, and
keeps anything already typed.

- The launcher has to be running for this. Closing its window while a game runs only hides it, and it ends with the game. Without the
  launcher, F8 still saves the mark, and you can describe it later in the **Bugs** tab.
- The **Bugs** tab shows all marks, newest first. The text can be changed there and is saved by itself.
- The text is stored in the mark's own `.txt`, under "What went wrong". There is no other database. Deleting the `.txt` and `.png`
  deletes the bug.
- Each bug has a **status**: New, Looking into it, Ready to retest, Fixed or Won't fix. It can be changed at any time, here or by whoever works on the bug, such as to Fixed after a retest.
- **Findings** shows what was found about the bug. They are read-only there and never mixed with your text.

### Status and findings files

Both are optional UTF-8 files beside the mark, with the same name. For `bug-20261229-173956.txt`:

- `bug-20261229-173956.status` holds one line, exactly one of the five statuses. Without the file the bug is New. The launcher writes it,
  others may too, and the last change counts.
- `bug-20261229-173956.findings.md` holds the findings, shown as plain text. The launcher never writes it.

The launcher shows a change within a moment, also while it is open. Write straight into the file: replacing it by a
rename can be refused while the launcher reads it. Leave the mark's `.txt` alone.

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
  "system": "Windows",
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

- `series` and `year`: for the order of the library, such as `"My Series"` and `2004`, the year the game first came out. Without a
  series, the title is used
- `args`: arguments for `start`
- `folder`: where the game's programs are, if not beside `start`
- `bugs`: where F8 saves, if not `logs\bugs` in that folder
- `about`: text for the About page
- `saves`: the folder or file with the saves, for the Open saves button
- `saveFiles`: which files are saves, for the Emulator Save Manager, such as `["saves/*", "profile.dat"]`. `*` also matches folders below.
  List only saves: the same folders often hold gigabytes of caches
- `saveRoot`: the folder `saveFiles` count from, if it is not `saves`
- `hardDisk`: what to expect from the game on a hard disk, shown before a move to one
- `install`: the whole folder of the game, if it is not the one with the `port.json`
- `parts`: only these folders inside `install` belong to the game, such as `["port", "game"]`
- `pause`: `false` if the game does not take being paused

## Updates

The launcher looks for a new release of this repository when it starts, and the button at the bottom left then says **Update to ...**. Nothing is downloaded
before you press **Update and restart**. The same button looks for updates at any time, and the check at the start can be switched off there.

- The download has to match the size and SHA-256 checksum GitHub lists for the release, and its version number.
- Only the program is replaced. Collections, notes, artwork and all else in `data` stay, and so do bug marks and saves, which are with the games.
- If the new version does not show its window, the one before it is put back, with the settings from before the update (`settings.json.before-update`).
- The check asks `api.github.com` for the newest release. Nothing about you or your games is sent.

### Making a release

Set `<Version>` in `src/UniversalLauncher.csproj`, push that, then push a tag of the same number, such as `v1.0.0`. The workflow in
`.github/workflows/release.yml` builds the program and makes a **draft** release with `UniversalLauncher.exe` in it. Its text comes from `notes/v1.0.0.md`
if there is such a file for the tag. Look it over, and publish it:
launchers see it from then on. The file name must stay as it is.

## Building

`build.cmd`, with the .NET SDK 10 or newer, puts the program in `app`. It is a WPF program in `src`. `--data <folder>` starts it with other data,
which is meant for tests. Every action is a normal button or list that can take the focus, so controller support can be added by turning controller
input into moving the focus and pressing.

## License

[MIT](LICENSE)
