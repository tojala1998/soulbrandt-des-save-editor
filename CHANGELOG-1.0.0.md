# Soulbrandt Save Editor 1.0.0: changes since 0.12.13

Version 1.0.0 is everything since **v0.12.13** (the last published release): one release's worth of work that was held back and pooled, including what was prepared as 0.13.0 but never published. Tested on Soulbrandt 0.2.1 with USA-region saves (`BLUS30443`) and on decrypted PS3 saves. Needs the .NET 8 Desktop Runtime.

**In short:** the editor now reads everything it knows about the game from your own copy of it (no game data ships with it, and no fallbacks), manages the game's four character slots, carries Thomas's stockpile much further, checks item burden and equip load, has undo and redo, a menu bar, keyboard shortcuts, in-app updates, a legal notice, and a first-run "Building editor from your game files" step.

---

## Game data: read from your own game, nothing shipped

- **Everything comes from your game folder.** Item and spell names (`names.json`, as before) and now also the game's tables (`gamedata.json`): upgrade limits, durability, weights, class starting stats, spell slot costs and their menu order, which armor fits which body, which items are keys, one-of-a-kind or fit a quick slot, which items the game never lists, and the HP and MP growth curves. Both files are made once, on this computer, from the game's `param` tables (read field by field through the game's own `paramdef` layouts) and `msg` text.
- **No built-in copies and no fallbacks.** The wiki-compiled `data/weapon-max-levels.json` is gone, and so are the built-in spell costs, sort keys, one-of-a-kind list, quick-slot list, armor body lists and class stat table. Without a game folder the editor doesn't run.
- **Public wiki numbers only where the game's tables don't have them:** stamina by Endurance and the Intelligence and Faith levels that earn spell slots. Both were checked against real saves, and both match exactly what the game's own program works out.
- **One versioned file.** `gamedata.json` replaces the separate `durability.json` and `weights.json` of earlier builds (they are deleted when it is made). When a newer editor reads more from the game, it rebuilds `gamedata.json` by itself from the folder Soulbrandt uses, or asks for the game folder again.
- **"Building editor from your game files."** First-time setup now comes before the character list: one prompt (it offers the folder Soulbrandt runs the game from, or lets you pick one, and says this is done once), then a progress window with a bar and the step it's on (reading item names, weapons, armor, rings, items, upgrade materials, spells, classes, stat growth; working out upgrade levels; saving), then straight on to the character list. No "done" message to click through.
- **Upgrade levels worked out from the game.** A weapon level counts when the game's recipe for it is a smith's upgrade (not a trade for another weapon, not a boss-soul trade). This matches the wikis for all 123 weapon families, and fixes Mace, Morning Star and Iron Knuckles, whose levels earlier versions couldn't apply.
- **Corrections that came with reading the game's own tables:**
  - The Thief's starting Vitality and Intelligence were swapped in the old built-in table (now 10 and 13, as in the game), which affected the class minimums.
  - Spells are ordered the way the game orders them.
  - The two debug catalysts and the unused Torch item are no longer offered.
  - *Give all* leaves out the items the game never lists (the unused "Large ... Shard" items and the Kick Item).

## Choosing a character: the game's four slots

- **One slot set at a time.** The first window shows Soulbrandt's normal saves, its co-op saves (**[Co-op]**) or a folder you chose, picked from *Slots in* at the top, as the four slots of the game's character select, in order, each with a crest, name, soul level and last-saved time; an empty slot says so.
- **Slot management.** The game's character select comes from a slot list (`04USER.DAT`), not from the character files, so the editor now manages it:
  - **[Not in game]** marks a character file the game won't list (one copied in by hand).
  - **Import a save here...** copies a character from anywhere (a decrypted PS3 save, a file someone sent you, the editor's storage) into an empty slot; on a full slot it first offers to store the slot's character away.
  - **Store...** moves a character out of its slot into `%LOCALAPPDATA%\Soulbrandt Save Editor\Stored characters`, freeing the slot.
  - **Move up / Move down** swap a character with the slot above or below (files and select-screen entry together).
  - **Delete...** removes a slot's character.
  - Delete and Store leave the slot exactly as the game leaves a never-used one. Every slot change needs the game closed and first backs up the whole save folder (`Backups\slots_<date>_<action>`). The slot list layout was worked out from game-made saves; a rebuilt entry matches the game's own byte for byte.
- **Choose another folder...** (the last entry of *Slots in*) adds any folder as a slot set and keeps it in the list. A folder with a `PARAM.SFO` outside Soulbrandt's is marked **[PS3 save]**; decrypted PS3 saves open and edit like any other. Encrypted PS3 saves can't be read.
- The window zooms with the others and remembers its size and place.

## Stockpile (Thomas)

- **Stays open beside the main window.** Changes in one show in the other at once; closing the main window closes it, and its changes are part of the character's unsaved changes (the usual save or discard question covers them).
- **Moving things:** double-click (or Enter) moves a row to the other side (equipped items stay on the character); pick several with Ctrl or Shift; an Amount splits a stack.
- **Remove** under either list takes picked items out of the game (an equipped item asks first, then is unequipped). **Delete** does the same from the keyboard. **Remove all** empties the box. The old *Remove from the stockpile* button is now *Delete*.
- **Store all** stores everything carried that isn't equipped. Its menu picks the kinds (weapons and shields, armor, rings, items) and what to keep (healing items, arrows and bolts, upgrade materials, one-of-a-kind items); keys and quest items always stay. **Include equipped items** (off to start, with a one-time warning) also unequips and stores equipped things within the same rules. Choices are remembered.
- **Give all** fills the box with what the character doesn't have yet, for the kinds ticked: weapons in every upgrade path at the highest level each allows, arrows, bolts and items 99 each, one-of-a-kind items once. **Leave out keys and quest items** (on to start); **Give key items only** gives one of each. It never goes past the box's 2,048 entries.
- **Right-click menus:** on the character's side *Store*, *Equip to* (submenu of the slots it fits, each showing what's in it) and *Remove*; on the stockpile side *Take*, *Take and equip to* and *Remove*. Right-clicking a picked row keeps the selection; right-clicking *Store all* or *Give all* opens its menu.
- **Weight tally** under each list; on the stockpile side it turns red and *Take* greys out when the picked items wouldn't fit the character's item burden. The box itself has no weight limit and shows its total weight.
- **Ctrl+A** selects everything in the list last used.
- The window remembers being maximized, so it can live on a second monitor.

## Item burden, equip load and one-of-a-kind items

- **Item burden** (everything carried, equipped included, against 70 + 2 x Vitality) and **equip load** (equipped weapons and armor, not arrows and bolts, against 29 + Endurance, in the Armor section), matching the game's Status screen. Great Strength and Herculean Strength rings add 50%, unrounded as the game shows it.
- The editor won't add, enlarge a stack, or take out of the stockpile past the item burden, as the game wouldn't let you pick it up.
- **Too heavy? Store all, then add.** When something wouldn't fit (or the inventory is full), the message offers to run Store all with its saved options and then do what you asked; **Options** shows the same ticks. The stack you're adding to is never stored, and Ctrl+Z takes it all back.
- **One-of-a-kind items** (keys, Crest of Vinland, Jade Hair Ornament, Augite of Souls, Brass Telescope, Nexial Binding, the eye stones and others, from the game's item table) are kept at one per character, carried or stored.
- **Quick slots** only offer what the game lets you equip there.

## Weapons and upgrade paths

- **Adding a weapon asks for its path, level and how many**, then adds them, scrolls to the new item and picks it (in the inventory and straight into the stockpile).
- **Right-click a weapon** (inventory or either stockpile list) for *Upgrade path* and *Level* submenus, the current one ticked.
- **Switching a path keeps the level when the new path has it, and otherwise takes the highest level the new path has** (a +10 Normal weapon switched to a path that ends at +5 becomes +5; a path that starts at +1 lifts a +0 to +1). This applies to the hand slots' path dropdown, the right-click menu and the Add dialog.
- The hand slots keep their level buttons, showing only the levels the weapon can reach.

## Lists, filters and equipment slots

- **Owned first in every pick-list** (weapon, armor, ring, ammo and quick-item slots, the add-item lists, the spell list): what the character has, marked *(equipped)*, *(owned)*, *(in storage)*, *(learned)* or *(memorized)*, then a line, then everything else.
- **Picking an *(in storage)* entry** in a slot takes it out of the stockpile into the slot, unless that would go over the item burden or fill the inventory.
- **Moving between slots:** an item already in another slot of the same kind shows where (*(in Item 2)*, *(in Ring 1)*, *(in Lt Hand 1)*); picking it moves it (a quick item with its count, a weapon with its level and path) and swaps whatever was there.
- **Filter** beside the add-an-item search (inventory and stockpile): tick the kinds to show (weapons, shields, arrows and bolts; armor; rings; items) or *Show everything*; each window remembers its ticks, and with more than one kind each name says its kind.
- **Right-click in the inventory:** *Equip to* a slot, or *Remove*.

## Spells

- **Learn all** and **Unlearn all** for every magic spell and miracle.
- Spell slot costs and the order spells are stored in now come from the game.

## Undo, redo and saving

- **Undo and redo** (Ctrl+Z, Ctrl+R or Ctrl+Y, also under *Edit*), up to 50 steps, in the main window and the stockpile. A burst of changes (scrolling a value, typing a name) is one step; *Learn all*, *Give all*, *Remove all* and *Undo all changes* are one step each. Opening or saving starts a fresh history.
- **Save is greyed out until something changed** (pressing it anyway says so), and it always asks you to confirm.
- **Current stamina is kept.** Stamina is stored as three values (current, maximum, base). Earlier versions wrote the same number to all three, so a save with a half-empty stamina bar was refilled; now the editor writes the maximum and base from Endurance and, like HP and MP, fills current stamina up only when its maximum changes.

## Window, menus and messages

- **Menu bar:** *File* (load another character, save, version history, show the save file, backups folder), *Edit* (undo, redo, undo all changes, learn or unlearn all spells, show all messages again), *View* (stockpile, zoom, full screen), *Help*.
- **Help > Check for updates** asks GitHub for the newest release and can install it in place: it keeps a copy of the current version in `%LOCALAPPDATA%\Soulbrandt Save Editor\App backups`, copies the new files over itself (files made from your game stay) and reopens. It also checks quietly at most once a day when the editor opens (can be switched off).
- **Help > Keyboard shortcuts** (F1) lists every shortcut.
- **Help > Legal notice:** not affiliated with Sony, FromSoftware, Atlus or Soulbrandt's author; no game data included; all game-derived information is read from your own game files or comes from public wiki numbers; please don't share `names.json` or `gamedata.json`.
- **Full screen** with F11 (or *View > Full screen*).
- **Fewer repeat messages:** *Give all* and *Store all* explain themselves once; unequip prompts have *Don't show this again*; *Edit > Show all messages again* brings them back.
- **Zoom shared by every window.** Ctrl +, Ctrl - and Ctrl 0 change every open window at once (main window, stockpile, character chooser), and new windows start at it. Windows can be any shape (snapped, maximized, dragged); the contents keep their proportions, centred, with scroll bars when a maximized or snapped window is zoomed past its size. Each window reopens where and how it was left.
- **Default size:** the same share of the screen on every monitor and display scaling (about 94% of the usable height), never off the screen.
- **Settings** (`%LOCALAPPDATA%\Soulbrandt Save Editor\settings.txt`) are now written safely: a temporary file replaces it, so it is never half-written or emptied.
- **Program icon** and taskbar icon.
- **Version history** rows scale with the display, and a backup that can't be read (missing, in use or damaged) says so instead of failing.

## Under the hood

- DarkUI trimmed to what the editor uses (docking, tree view, menus and other unused parts removed), with per-window scaling and fixes in the list view, scroll bars, spinners, combo boxes, buttons and check boxes (see THIRD-PARTY-NOTICES.md).
- New: `GameData.cs` (reads the game's tables), `BuildDialog.cs` (the first-run progress window), `SlotTable.cs` (the game's slot list), `WeaponAddDialog.cs`, `DarkMenu.cs` (dark menus), `ZoomForm.cs` (shared zoom), `Updater.cs`. `DurabilityBuilder.cs` was folded into `GameData.cs`.
- `.gitignore` keeps `gamedata.json` (and the old `durability.json` and `weights.json`) out of the repository.
- docs/SAVE-FORMAT.md: stamina's three values, the stockpile layout, how upgrade levels are found in the game's tables, and where each base curve comes from.

## Still not supported, or unverified

- **Encrypted PS3 saves** (the files a real PS3 writes, with `PARAM.PFD`) can't be read, and the editor can't encrypt a save for a PS3. Decrypted PS3 saves work; to use one on a PS3 again it must be re-encrypted with another tool.
- **Other regions** than the USA version are untested.
- **Edited stockpiles** haven't been tried in the game yet: test on a copy first.
- Memorized-spell counters, ring 2 and quick items 3 and 4, and the tendency scale are still best guesses (see the README's known gaps).
