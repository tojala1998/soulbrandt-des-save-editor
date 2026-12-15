# Soulbrandt Save Editor for Demon's Souls

A Windows save editor for characters saved by **[Soulbrandt](https://github.com/JonathanDC64/Soulbrandt)**, the PC recompilation of Demon's Souls.

> **Made for Soulbrandt specifically, and tested on Soulbrandt 0.2.1** (the version shown on its title screen) with USA-region saves (`BLUS30443`). Other Soulbrandt versions may work, but I haven't checked. It edits Soulbrandt's plain `USER.DAT` files. It does **not** open encrypted PS3 or RPCS3 saves (the ones with a `PARAM.PFD`); see [Not supported](#not-supported).

Not affiliated with, or endorsed by, Soulbrandt's author, Sony, FromSoftware or Atlus. *Demon's Souls* is a trademark of its owners. No game data is included in this repository; the editor makes its own item list from your game folder on first run (see [Getting names.json](#getting-namesjson)).

## What it does

- **Pick a character at launch.** A selector window lists every character in Soulbrandt's save folders, normal characters first and then seamless co-op ones tagged **[Co-op]**, each in save-slot order, with a crest (the save holds no portrait: the game draws faces itself), the name, the soul level and when it was last saved. Double-click one to edit it. The editor finds the folders from Soulbrandt's own records (the standard `%LOCALAPPDATA%\Soulbrandt\gamedata`, a portable install next to `Soulbrandt.exe`, and the folder named at the top of Soulbrandt's log), so there is no file picker to deal with; *Browse for a file...* is still there as a fallback. *Load another character...* in the editor closes it (asking whether to save, discard or keep editing) and brings the selector back.
- **Safe saving.** *Save...* lists every change and asks you to confirm. The game keeps two files for each character (for example `USER.DAT` and `2USER.DAT`), and the editor treats them as one character: it copies both current files into a `Backups` folder under `%LOCALAPPDATA%\Soulbrandt Save Editor` (`name_YYYY-MM-DD_HH-mm-ss.DAT`, with `coop_` in front for co-op characters), checks the copies, writes your edit to both files, and re-reads them to verify. It refuses to save while Soulbrandt is running.
- **Character:** name, starting class, the eight stats (soul level and the "levels bought" value are kept consistent), souls held, character tendency and the six world tendencies (named by area).
- **Equipment:** every weapon, ring, armor and quick-item slot (all five quick items, each with its count), grouped into Weapons, Rings, Armor and Items boxes, by dropdown or typing. Empty slots use the game's real "No Equipment" items (leaving an armor slot blank makes the character invisible).
- **Upgrade levels and paths:** per weapon, the infusion/type is a dropdown and the levels are two rows of buttons, showing only the levels that weapon can reach (limits compiled from public wikis, see `data/weapon-max-levels.json`).
- **Inventory:** add, remove and set the stack count of items. Stackable items stack onto an existing entry; gear is added as separate entries.
- **Spells and miracles:** a slot-based builder in the style of the Mugen Monkey planner. It shows how many magic and miracle slots are free; magic slots come only from Intelligence and miracle slots only from Faith (they can't be edited separately, and lowering a stat drops the most recently memorized spells that no longer fit), each spell you pick takes its slots, and the number of empty dropdowns is the number of slots left. Picking a spell also learns it. A separate list shows what is learned.
- **Class minimums:** stats can't go below the starting class's value (Royalty Vitality 8, Knight Strength 14, and so on) unless you tick the switch at the top. It is off by default, and turning it off again raises any stat that is below its minimum.
- **Choosing characters:** the first window lists the characters in Soulbrandt's save folders. **Choose folder...** lists another folder instead (kept for next time; **Use Soulbrandt's folders** goes back), **Browse for a file...** opens one character file from anywhere, and a folder or file given on the command line opens that. A folder outside Soulbrandt's own that has a `PARAM.SFO` is marked **[PS3 save]**; decrypted PS3 saves open and edit like any other. Encrypted ones (the files a real PS3 writes) can't be read yet, and the window says so.
- **Item burden and equip load:** the main window shows what the character carries (item burden, limit 70 + 2 x Vitality) and what is equipped (equip load, limit 29 + Endurance). The game won't let a character pick up more than the item burden allows, so the editor won't add, enlarge or take out of Thomas's stockpile past it; the stockpile itself has no weight limit. Weights are read from your own copy of the game (weights.json, made on first run, never shipped). The limits come from the game's wiki, so treat them as close, not proven; the Ring of Herculean Strength is not counted.
- **Stockpile (Thomas):** **Stockpile (Thomas)...** opens his storage box next to the character's items. Move things across with Store and Take (pick several with Ctrl or Shift; an Amount splits a stack), add anything to the box directly, or remove things from it. A save made by a cheat tool often keeps all its weapons and armor in the box, not on the character. Edited boxes are untested in the game so far.
- **Version history:** every save keeps a dated copy of the file it replaced. **Version history...** lists them for the character you have open (newest first, with level, class and souls), shows what reverting would change, and **Revert to this version** restores it. The file as it was before the revert is backed up too, so a revert can be undone. Backups are in `%LOCALAPPDATA%\Soulbrandt Save Editor\Backups` (older versions kept them in a `Backups` folder next to the program; those are listed too).
- **Soul memory (estimate, display only):** next to *Souls held* a greyed-out *Soul memory (est.)* readout shows a guess at what soul memory would be at the current level: the loaded value plus or minus the souls the level change costs (it can go below 0 here). Nobody has confirmed the game counts levels this way, and the editor does not change soul memory in the save. Next to *Soul Level* it also shows how far you are from the level you loaded (+5 levels in green, -33 levels in red). See docs/SAVE-FORMAT.md.
- **HP, MP and stamina follow your stats:** the game stores these as fixed numbers and doesn't recalculate them when a save loads, so the editor writes them from the stat tables (Vitality for HP, Intelligence for MP, Endurance for stamina) along with form and gear effects (soul form, Cling Ring, Silver Coronet, Silver and Insanity Catalysts). See docs/SAVE-FORMAT.md.
- **Scales as a whole:** drag any edge or corner and the window keeps its shape while everything inside grows or shrinks with it (a preview follows the mouse, and the sharp layout draws when you let go). **Ctrl +** and **Ctrl -** zoom in steps, **Ctrl 0** goes back to the size that suits your screen and display scaling. The size you choose is remembered. A failed load keeps the window open, with a **Load another character** button.

## Requirements

- Windows 10 or 11
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) to build (the .NET 8 Desktop Runtime is enough to run a build)

## Getting `names.json`

The editor shows item and spell names read from **your own copy of the game**, so none are included here. You don't have to do anything: the first time you run the editor it asks for them.

- If you've run Soulbrandt, the editor reads the game folder Soulbrandt used from Soulbrandt's own log (`%LOCALAPPDATA%\Soulbrandt\logs`) and offers it to you.
- Otherwise (or if you answer No) it asks you to pick your Demon's Souls game folder: the one that contains `PS3_GAME`, for example a PS3 dump.

It reads the item text from `PS3_GAME\USRDIR\msg\...\item.msgbnd` (plain or `.dcx`), writes `names.json` next to the program (or into `%LOCALAPPDATA%\Soulbrandt Save Editor` if that folder can't be written to), shows a success message, and then opens your character. It only happens once. Please don't share the file: it contains the game's text.

`tools/extract_names.py` makes the same file from the command line, if you prefer.

The same way, the editor makes `durability.json` (the most durability each weapon and armor piece can have, so gear you add starts at the right value) from the `param` tables of the same game folder. It does this silently, from the folder Soulbrandt's log names or the one you picked, and it is not included here either. Without it the editor still works; added gear just keeps whatever durability it was given.

## Build and run

```powershell
dotnet build src\SaveEditor\SaveEditor.csproj -c Release
src\SaveEditor\bin\Release\net8.0-windows\DeS-Soulbrandt-SaveEditor.exe
```

Soulbrandt keeps characters under `%LOCALAPPDATA%\Soulbrandt\gamedata\dev_hdd0\home\00000001\savedata\BLUS30443DEMONSS005`. The game keeps **two generations** of each character (for example `USER.DAT` and `2USER.DAT`). The editor pairs them (same folder, same name, class and body, and nearly identical contents), opens the newer one and writes your edit to both. Close the game before saving. After an edit, load the character in the game and save once: the game refreshes the profile list entry itself.

## Not supported

- Encrypted PS3 / RPCS3 saves (`PARAM.PFD`) and converting between that format and Soulbrandt's. This may come later.
- Other regions' saves are untested.
- The storage box and anything outside the character file (world state, bosses, NPCs).

## Known gaps and unverified details

- **Memorized spells:** the memory list is written the way a real save shows it, but the two counter words next to it (slots used, spells memorized) were both `1` in every sample I had, so which is which is a best guess.
- **Slot costs:** taken from the Fextralife wiki. Cloak and Demon's Prank had no cost on the page I read and are assumed to cost 1.
- **Ring 2 and quick items 3 and 4:** slot positions inferred, not confirmed in game.
- **Tendency values:** the range and scale are not confirmed.
- **Weapon level limits** for Mace, Morning Star and Iron Knuckles are not applied because their layout in the game text differs.
- Spell *sort keys* for spells I hadn't seen in a real save are guessed from the observed grouping.

Back up your saves before experimenting. The editor makes a backup on every save, but it is early software.

## Credits

- **[Soulbrandt](https://github.com/JonathanDC64/Soulbrandt)** by JonathanDC64 (MIT): the recompilation this tool exists for.
- **[Wulf2k's DeS-SaveEdit](https://github.com/Wulf2k/DeS-SaveEdit):** the original Demon's Souls save editor, and the reference I used to cross-check where fields live in a character file. No code was copied; this editor is written from scratch and verified against Soulbrandt saves.
- **[DarkUI](https://github.com/RobinPerris/DarkUI)** by Robin Perris (MIT): the dark WinForms controls in `src/DarkUI` (with a modified palette).
- The look and layout are inspired by [Mugen Monkey's Demon's Souls planner](https://www.mugenmonkey.com/demonssouls).
- Weapon upgrade limits, spell slot costs and tutorial item lists were compiled from the [Fextralife](https://demonssouls.wiki.fextralife.com/) and [Demon's Souls English (wikidot)](https://demonssouls.wikidot.com/) wikis. Only facts (numbers) are used.

See [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md). Notes on the file layout are in [docs/SAVE-FORMAT.md](docs/SAVE-FORMAT.md).

## License

[MIT](LICENSE) for everything written for this project. DarkUI keeps its own MIT license (`src/DarkUI/LICENSE`). The game, its text and any item names are not covered and are not distributed.
