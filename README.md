# Soulbrandt Save Editor for Demon's Souls

A Windows save editor for the original **Demon's Souls** (PS3, 2009), made for characters saved by **[Soulbrandt](https://github.com/JonathanDC64/Soulbrandt)**, the PC recompilation of the game. It also opens **decrypted** PS3 saves.

> **Tested on Soulbrandt 0.2.1 and 0.2.2** (the version shown on its title screen) with USA-region saves (`BLUS30443`), and on decrypted PS3 saves of the USA version. Other regions may work, but haven't been checked.
>
> **Not for the 2020 PS5 remake**, whose saves are completely different. **Encrypted PS3 saves** (the files a real PS3 writes, with a `PARAM.PFD`) can't be read, and the editor can't encrypt a save for a PS3; see [Not supported](#not-supported).

What's new: [CHANGELOG-1.1.0.md](CHANGELOG-1.1.0.md) (1.1.0, private bug reports from inside the editor) and [CHANGELOG-1.0.0.md](CHANGELOG-1.0.0.md) (1.0.0).

## Contents

- [Legal notice](#legal-notice)
- [Download and install](#download-and-install)
- [First run: building the editor from your game](#first-run-building-the-editor-from-your-game)
- [Choosing a character](#choosing-a-character)
- [Editing a character](#editing-a-character)
- [Stockpile (Thomas)](#stockpile-thomas)
- [Saving, backups and undo](#saving-backups-and-undo)
- [Window, menus and updates](#window-menus-and-updates)
- [Keyboard and mouse shortcuts](#keyboard-and-mouse-shortcuts)
- [Where the editor keeps its files](#where-the-editor-keeps-its-files)
- [Not supported](#not-supported)
- [Reporting bugs](#reporting-bugs)
- [Requesting features](#requesting-features)
- [Build from source](#build-from-source)
- [Credits](#credits)
- [License](#license)

## Legal notice

The Soulbrandt Save Editor is a fan-made tool. It is not affiliated with, or endorsed by, Sony Interactive Entertainment, FromSoftware, Atlus or the author of Soulbrandt. *Demon's Souls* and its names belong to their owners.

**No game data comes with the editor**, in this repository or in a release. All game-derived information it uses is either:

- **read from your own copy of the game** (item and spell names, upgrade levels, durability, weights, class starting stats, item rules, HP and MP growth) and kept on your computer in `names.json` and `gamedata.json`; or
- **public wiki information** (such as stamina by Endurance, the stat levels that earn spell slots and the effects of rings and catalysts): only the numbers, no wiki text.

Please don't share `names.json` or `gamedata.json`: they contain the game's text and data.

The editor is free and open source under the [MIT license](LICENSE) and is provided as is, without warranty. The same notice is in the editor under *Help > Legal notice*; sources are listed in [Credits](#credits) and [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

## Download and install

1. Install the **[.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0)** (Windows 10 or 11) if you don't have it.
2. Download the `DeS-Soulbrandt-SaveEditor-v....zip` of the newest release from [Releases](https://github.com/tojala1998/soulbrandt-des-save-editor/releases) and unzip it anywhere.
3. Run `DeS-Soulbrandt-SaveEditor.exe`.

Later versions can be installed from inside the editor with *Help > Check for updates*.

## First run: building the editor from your game

Everything the editor knows about the game (item and spell names, upgrade limits, durability, weights, class starting stats, spell slot costs and order, which armor fits which body, which items are keys, one-of-a-kind or fit a quick slot, which items the game never lists, the HP and MP curves) is read from **your own copy of the game**. **The editor needs a Demon's Souls game folder** (the one that contains `PS3_GAME`) and won't run without one.

The first time you run it, before the character list:

1. A **Game data needed** message explains this. If you've run Soulbrandt, it offers the game folder Soulbrandt uses (read from Soulbrandt's log in `%LOCALAPPDATA%\Soulbrandt\logs`); answer No to pick a folder yourself. Without Soulbrandt it asks you to pick your Demon's Souls game folder (for example a PS3 dump).
2. A **Building editor from your game files** window shows a progress bar and what it is reading: the item text from `PS3_GAME\USRDIR\msg\...\item.msgbnd` (plain or `.dcx`) and the game's tables from `PS3_GAME\USRDIR\param` (laid out by `USRDIR\paramdef`).
3. When the bar completes, the character list opens.

The results are saved as `names.json` and `gamedata.json` next to the program (or in `%LOCALAPPDATA%\Soulbrandt Save Editor` if that folder can't be written to). It only happens once: after that the game folder isn't needed, unless a later version of the editor reads something new from it. It then rebuilds `gamedata.json` by itself from the folder Soulbrandt uses (with the same progress window), or asks for the folder again.

`tools/extract_names.py` makes `names.json` from the command line, if you prefer.

## Choosing a character

- **The first window shows one slot set at a time:** Soulbrandt's normal saves, its co-op saves (tagged **[Co-op]**) or a folder you chose, picked from *Slots in* at the top. It shows the four slots of the game's character select in order, each with a crest (the save holds no portrait: the game draws faces itself), the name, the soul level and when it was last saved; an empty slot says so. Double-click a character (or press Enter) to edit it.
- **Where it looks:** Soulbrandt's own records say where its saves are (the standard `%LOCALAPPDATA%\Soulbrandt\gamedata`, a portable install next to `Soulbrandt.exe`, and the folder named at the top of Soulbrandt's log). Normal characters are in `...\dev_hdd0\home\00000001\savedata\BLUS30443DEMONSS005`, co-op ones in `savedata-coop`.
- **Choose another folder...**, the last entry of *Slots in*, adds any folder as a slot set and keeps it in the list. A folder outside Soulbrandt's own that has a `PARAM.SFO` is marked **[PS3 save]**; decrypted PS3 saves open and edit like any other.
- **A character file or folder given on the command line** opens straight away (a folder: only that folder is listed).
- **Two files per character:** the game keeps two generations of each character (for example `USER.DAT` and `2USER.DAT`). The editor pairs them (same folder, same name, class and body, nearly identical contents), opens the newer one and writes your edit to both.

### Game slots

The game's character select is drawn from a slot list (`04USER.DAT`), not from the character files, so a character copied into the save folder by hand doesn't show in the game. The editor manages that list:

- **[Not in game]** marks a character the game won't list. Store it away and import it back, and it is listed.
- **Import a save here...** copies a character from anywhere (a decrypted PS3 save, a file someone sent you, or the editor's storage) into an empty slot and lists it. On a full slot it first offers to store the slot's character away.
- **Store...** moves a character out of its slot into the editor's storage (`%LOCALAPPDATA%\Soulbrandt Save Editor\Stored characters`), freeing the slot. It can be imported again later.
- **Move up** and **Move down** swap a character with the slot above or below (its files and its select-screen entry move together).
- **Delete...** removes a slot's character (one imported by mistake, say).
- Delete and Store leave the slot exactly as the game leaves a slot it has never used: no files, and a blank entry in the slot list.
- Every slot change needs the game closed and backs up the whole save folder first (`Backups\slots_<date>_<action>`). The slot list's layout was worked out from game-made saves; a rebuilt entry matches the game's own byte for byte.

## Editing a character

- **Character:** name, starting class, the eight stats (soul level and the "levels bought" value are kept consistent), souls held, character tendency and the six world tendencies (named by area).
- **Class minimums:** stats can't go below the starting class's value (Royalty Vitality 8, Knight Strength 14, and so on) unless you tick *Allow stats below the class minimum* at the top. It is off by default, and turning it off again raises any stat that is below its minimum.
- **HP, MP and stamina follow your stats:** the game stores these as fixed numbers and doesn't recalculate them when a save loads, so the editor writes them from the stat curves (Vitality for HP, Intelligence for MP, Endurance for stamina) along with form and gear effects (soul form, Cling Ring, Silver Coronet, Silver and Insanity Catalysts). Current HP, MP and stamina are filled up only when their maximum changes. See [docs/SAVE-FORMAT.md](docs/SAVE-FORMAT.md).
- **Soul memory (estimate, display only):** next to *Souls held*, a greyed-out *Soul memory (est.)* shows a guess at soul memory at the current level: the loaded value plus or minus the souls the level change costs. Nobody has confirmed the game counts it this way, and the editor doesn't change soul memory in the save. Next to *Soul Level* it shows how far you are from the level you loaded (+5 levels in green, -33 in red).
- **Equipment:** every weapon, ring, armor and quick-item slot (all five quick items, each with its count), grouped into Weapons, Rings, Armor and Items boxes, by dropdown or typing. Empty slots use the game's real "No Equipment" items (leaving an armor slot blank makes the character invisible). Quick slots only offer what the game lets you equip there.
- **Upgrade levels and paths:** each hand slot has its path (infusion) as a dropdown and its levels as buttons, showing only the levels that weapon can reach. **Switching the path keeps the level when the new path has it; otherwise the weapon takes the highest level the new path has** (a +10 Normal weapon switched to a path that ends at +5 becomes +5).
- **Moving between slots:** something already in another slot of the same kind shows where it is, such as *(in Item 2)*, *(in Ring 1)* or *(in Lt Hand 1)*. Picking it moves it (a quick item with its count, a weapon with its level and path), and whatever was in the new slot swaps into the old one.
- **Owned first in every list:** each pick-list (weapon, armor, ring, ammo and quick-item slots, the add-item lists, the spell list) starts with what the character already has, marked *(equipped)*, *(owned)*, *(in storage)*, *(learned)* or *(memorized)*, then a line, then everything else. Picking an *(in storage)* entry in a slot takes it out of Thomas's stockpile and puts it in the slot, unless that would go over the item burden or fill the inventory.
- **Inventory:** add, remove and set the stack count of items. Stackable items stack onto an existing entry; gear is added as separate entries. **Right-click** an item for *Equip to* a slot (what was there goes back to the inventory) or *Remove*; right-click a weapon for *Upgrade path* and *Level* submenus.
- **Adding a weapon** that has more than one path or level first asks for its path, its level and how many copies, then adds them, scrolls the list to the new item and picks it.
- **Filter for adding items:** beside the add-an-item search, **Filter** ticks which kinds to show (weapons, shields, arrows and bolts; armor; rings; items), with *Show everything* to go back. With more than one kind, each name says its kind. The inventory and Thomas's window remember their own ticks.
- **Item burden and equip load:** the main window shows what the character carries (item burden: everything, equipped included; limit 70 + 2 x Vitality) and what is equipped (equip load: weapons and armor, not arrows and bolts; limit 29 + Endurance). Both match the game's Status screen. Great Strength and Herculean Strength rings add 50%, unrounded as the game shows it; the Ring of Uneven Scales has no published amount and is not counted. The game won't let a character pick up more than the item burden allows, so the editor won't add, enlarge or take out of the stockpile past it.
- **Too heavy? Store all, then add:** when adding an item, raising a stack, picking a new item for a slot or taking one out of the stockpile would go over the item burden (or the inventory is full), the message offers **Store all, then add** (or *take it* / *equip it*). It runs Store all with its saved options, then does what you asked; **Options** beside it shows the same ticks as Store all's menu. The stack you're adding to is never stored, and Ctrl+Z takes it all back.
- **One-of-a-kind items:** keys, the Crest of Vinland, the Jade Hair Ornament, the Augite of Souls, the Brass Telescope, the Nexial Binding, the eye stones and the other items the game won't let you drop or stack are kept at one per character (carried or in the stockpile). The list comes from the game's own item table.
- **Spells and miracles:** a slot-based builder in the style of the Mugen Monkey planner. It shows how many magic and miracle slots are free; magic slots come only from Intelligence and miracle slots only from Faith (lowering a stat drops the most recently memorized spells that no longer fit). Each spell you pick takes its slots, and the number of empty dropdowns is the number of slots left. Picking a spell also learns it. A separate list shows what is learned (double-click or Enter memorizes one); **Learn all** learns every magic spell and miracle at once, **Unlearn all** forgets them all.

## Stockpile (Thomas)

**Stockpile (Thomas)...** (or *View > Stockpile*) opens his storage box next to the character's items. A save made by a cheat tool often keeps all its weapons and armor in the box, not on the character.

- **It stays open beside the main window:** what you change in one shows in the other at once. Closing the main window closes it too; its changes are part of the character's unsaved changes, so the usual save or discard question covers them.
- **Moving things:** Store and Take, or double-click (or Enter) a row to move it to the other side. Pick several with Ctrl or Shift; an Amount splits a stack. Equipped items stay on the character.
- **Remove** under either list (or **Delete**) takes the picked items out of the game. Removing or storing an equipped item asks first, then unequips it. **Remove all** empties the box.
- **Store all** (under the character's list) stores everything the character carries that isn't equipped. Its menu picks the kinds to store (weapons and shields, armor, rings, items) and what to keep on the character (healing items, arrows and bolts, upgrade materials, one-of-a-kind items); keys and quest items always stay. **Include equipped items** (off to start, with a one-time warning) also unequips and stores equipped things, within the same kinds and keep rules. The choices are remembered.
- **Give all** (beside *Add*) has a menu like Store all's: **Give now** fills the box with what the character doesn't have yet, for the kinds ticked (weapons, shields, arrows and bolts; armor; rings; items); **Leave out keys and quest items** (on to start) decides whether those come too; **Give key items only** gives one of each key and quest item. Weapons come in every upgrade path at the highest level each allows, arrows, bolts and items 99 each, one-of-a-kind items once. It never goes past the box's 2,048 entries, and it leaves out items the game never lists.
- **Right-click** an item: on the character's side *Store*, *Equip to* (a submenu of the slots it fits, each showing what's in it now) and *Remove*; on the stockpile's side *Take*, *Take and equip to* and *Remove*; on a weapon, *Upgrade path* and *Level*. Right-clicking a picked row keeps the whole selection. Right-clicking *Store all* or *Give all* opens its menu.
- **Weight tally:** under each list, what the picked items weigh. On the stockpile side it turns red and *Take* greys out when they wouldn't fit the character's item burden. The box itself has no weight limit and shows its total weight.

## Saving, backups and undo

- **Save...** is greyed out until you change something, lists every change and asks you to confirm. It refuses to save while Soulbrandt is running.
- **Backups on every save:** both files of the character are copied to `%LOCALAPPDATA%\Soulbrandt Save Editor\Backups` (`name_YYYY-MM-DD_HH-mm-ss.DAT`, with `coop_` in front for co-op characters), the copies are checked, your edit is written to both files and they are read back to verify.
- **Version history...** lists the backups of the character you have open (newest first, with level, class and souls), shows what reverting would change, and **Revert to this version** restores one. The file as it was before the revert is backed up too, so a revert can be undone. Backups kept next to the program by older versions are listed too.
- **Undo and redo:** **Ctrl+Z** undoes and **Ctrl+R** (or Ctrl+Y) redoes, up to 50 steps, in the main window and the stockpile window (also under *Edit*). A burst of changes (scrolling a level, a tendency or a count, typing a name) is one step; *Learn all*, *Give all*, *Remove all* and *Undo all changes* are a step each. Opening or saving a character starts a fresh history. **Undo all changes** goes back to the file as loaded.
- **Load another character...** closes the character (asking whether to save, discard or keep editing) and brings the character list back.
- After an edit, load the character in the game and save once: the game refreshes its own profile entry.

## Window, menus and updates

- **Menu bar:** *File* (load another character, save, version history, show the save file, the backups folder), *Edit* (undo, redo, undo all changes, learn or unlearn all spells, show all messages again), *View* (stockpile, zoom in and out, default size, full screen) and *Help* (check for updates, read me, all releases, report a bug, request a feature, keyboard shortcuts, legal notice, about).
- **Check for updates** (*Help*) asks GitHub for the newest release and can install it: the editor downloads it, keeps a copy of the version you have in `%LOCALAPPDATA%\Soulbrandt Save Editor\App backups`, closes, copies the new files over itself (your `names.json`, `gamedata.json` and settings stay) and opens again. It also checks quietly when it opens, at most once a day; switch that off in the *Help* menu.
- **Scales as a whole:** a window can be any shape (drag an edge, snap it to half the screen, maximize it). Everything inside grows or shrinks together at its own proportions, as big as fits, centred (a preview follows the mouse, and the sharp layout draws when you let go). **Ctrl +** and **Ctrl -** zoom in steps; **Ctrl 0** goes back to the default size: the same share of the screen on every monitor and display scaling (about 94% of the height it can have), never running off the screen.
- **Shared zoom:** zooming in any window (the main window, the stockpile, the character list) changes every open window at once, and windows opened later start at it. A maximized or snapped window keeps its place and shows its contents at the new zoom (with scroll bars if they no longer fit). The zoom and each window's size and place are remembered (the main and stockpile windows also remember being maximized), so the main window can fill one monitor and the stockpile another.
- **Full screen:** **F11** (or *View > Full screen*) fills the screen, menu bar included; F11 again goes back.
- **Fewer repeat messages:** *Give all* and *Store all* explain what they do the first time only; the unequip prompts have *Don't show this again*; *Edit > Show all messages again* brings back every message you hid.
- A failed load keeps the window open, with a **Load another character** button.

## Keyboard and mouse shortcuts

Also listed in the editor under *Help > Keyboard shortcuts* (**F1**).

**Main window**

| Keys | Does |
|---|---|
| Ctrl+S | Save |
| Ctrl+O | Load another character |
| Ctrl+Z | Undo (up to 50 steps) |
| Ctrl+R or Ctrl+Y | Redo |
| Ctrl + / Ctrl - | Zoom in / out (every open window) |
| Ctrl 0 | Default size |
| F11 | Full screen (F11 again to leave it) |
| F1 | Keyboard shortcuts |
| Delete | Remove the picked inventory item |
| Right-click an inventory item | Equip to a slot, upgrade path and level, or Remove |
| Double-click or Enter on a learned spell | Memorize it |
| Mouse wheel on a number | Change it (one burst = one undo step) |

**Stockpile (Thomas)**

| Keys | Does |
|---|---|
| Double-click or Enter | Move to the other side |
| Delete | Remove what is picked |
| Right-click | Store / Take, equip to a slot, upgrade path and level, Remove |
| Right-click *Store all* or *Give all* | Open its menu |
| Ctrl+A | Select all in the list last used |
| Shift+click / Ctrl+click | Pick a range / several |
| Ctrl+Z / Ctrl+R | Undo / redo |

**Pick-lists** (slots, add item, learn)

| Keys | Does |
|---|---|
| Type | Search |
| Up / Down, Enter | Choose |
| Esc | Close the list |

**Character list**

| Keys | Does |
|---|---|
| Double-click or Enter | Edit the character |

## Where the editor keeps its files

| What | Where |
|---|---|
| `names.json`, `gamedata.json` (made from your game; don't share) | Next to the program, or `%LOCALAPPDATA%\Soulbrandt Save Editor` if that folder can't be written to |
| Settings (zoom, window places, choices, hidden messages) | `%LOCALAPPDATA%\Soulbrandt Save Editor\settings.txt` |
| Save backups and slot-change backups | `%LOCALAPPDATA%\Soulbrandt Save Editor\Backups` |
| Stored characters | `%LOCALAPPDATA%\Soulbrandt Save Editor\Stored characters` |
| Earlier versions of the program (kept by updates) | `%LOCALAPPDATA%\Soulbrandt Save Editor\App backups` |
| Error log (every error the editor shows, with the time; about the last 128 KB) | `%LOCALAPPDATA%\Soulbrandt Save Editor\errors.log` |
| Copies of the bug reports you've sent (*Help > Report a bug...*) | `%LOCALAPPDATA%\Soulbrandt Save Editor\Reports` (`bug-report-<date_time>.zip`) |

The editor never changes your game folder; it only reads from it.

## Not supported

- **Encrypted PS3 saves** (`PARAM.PFD`, the files a real PS3 writes) can't be read, and the editor can't encrypt or re-sign a save for a PS3. Decrypted PS3 saves open and edit; to use one on a PS3 again it has to be re-encrypted with another tool, and that round trip hasn't been tested.
- **RPCS3 saves** in their protected form are not supported either.
- **The PS5 remake** (2020) uses a different save format.
- **Other regions** than the USA version are untested.
- **Anything outside the character file:** world state, bosses, NPCs.

## Reporting bugs

Found something wrong, or something the game shows differently from the editor? Please report it, even if you're not sure it's a bug.

1. In the editor window, choose *Help > Report a bug...* (the character list has no Help menu: for a problem there, open any character first and say it happened in the character list), give a short summary and say what happened. Leave *Attach report files (Recommended)* ticked (*What's in them?* lists them): without them, a fix can't be promised.
2. Click **Send report**. The editor lists every file it will send and asks first.
3. Click **Yes**. The report is sent **privately to the editor's author**, used only to fix bugs, and deleted if you ask. No GitHub account is needed and nothing is made public. The editor then shows the report's id: to have it deleted, open an issue here with that id.

If sending fails (no internet, the service is busy or down, or the report is over 2 MB), the editor offers to **post it on GitHub instead**: a public issue opens with your text filled in, and File Explorer shows the zip to drag into it (that needs a free GitHub account). A copy of every report sent with its files stays in `%LOCALAPPDATA%\Soulbrandt Save Editor\Reports`.

The report holds a `report.txt` (your text, the editor, Soulbrandt, Windows and .NET versions, display scaling, your unsaved changes and any error details), the open character's save files, a copy with your unsaved edits, its newest backup, the editor's error log and settings, and Soulbrandt's latest log. Your Windows user name, PC name and user folders are taken out of every text file. A character file holds only that character, its name included. `names.json` and `gamedata.json` are never included.

If the editor hits an unexpected error, it says **Something went wrong** and offers to report it with the error details included. If it acts strangely afterwards, close and reopen it.

**If the editor won't open:** open an issue at <https://github.com/tojala1998/soulbrandt-des-save-editor/issues/new> and attach `errors.log` from `%LOCALAPPDATA%\Soulbrandt Save Editor` and a zipped copy of the save. Don't attach `names.json` or `gamedata.json`: they contain the game's text and data.

## Requesting features

Want the editor to do something it doesn't yet? Feature requests are welcome.

1. Check the [open issues](https://github.com/tojala1998/soulbrandt-des-save-editor/issues) first. If someone has already asked for the same thing, add a thumbs-up or a comment there instead of opening a new one.
2. Otherwise choose *Help > Request a feature...* in the editor: it opens a new issue with the title started as **Feature request:**. (Without the editor, open one at <https://github.com/tojala1998/soulbrandt-des-save-editor/issues/new> and start the title the same way.)
3. Say what you'd like to be able to do and why (what you're trying to do in the game), and, if you have an idea, how you picture it working in the editor. A screenshot or sketch helps.

## Build from source

Needs the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0).

```powershell
dotnet build src\SaveEditor\SaveEditor.csproj -c Release
src\SaveEditor\bin\Release\net8.0-windows\DeS-Soulbrandt-SaveEditor.exe
```

Notes on the save file layout are in [docs/SAVE-FORMAT.md](docs/SAVE-FORMAT.md).

## Credits

- **[Soulbrandt](https://github.com/JonathanDC64/Soulbrandt)** by JonathanDC64 (MIT): the recompilation this tool exists for.
- **[Wulf2k's DeS-SaveEdit](https://github.com/Wulf2k/DeS-SaveEdit):** the original Demon's Souls save editor, and the reference I used to cross-check where fields live in a character file. No code was copied; this editor is written from scratch and verified against Soulbrandt saves.
- **[DarkUI](https://github.com/RobinPerris/DarkUI)** by Robin Perris (MIT): the dark WinForms controls in `src/DarkUI` (trimmed, with a modified palette and per-window scaling).
- The look and layout are inspired by [Mugen Monkey's Demon's Souls planner](https://www.mugenmonkey.com/demonssouls).
- Stamina by Endurance, the spell slot breakpoints and the ring and catalyst effects are public wiki numbers ([Seesaa Demon's Souls wiki](https://seesaawiki.jp/demonssouls/), [Fextralife](https://demonssouls.wiki.fextralife.com/)), checked against real saves. Only facts (numbers) are used; everything else comes from your own game files.

See [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

## License

[MIT](LICENSE) for everything written for this project. DarkUI keeps its own MIT license (`src/DarkUI/LICENSE`). The game, its text and any item names are not covered and are not distributed.
