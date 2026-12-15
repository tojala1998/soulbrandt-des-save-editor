# Third-party notices

## DarkUI (included in `src/DarkUI`)

- Source: https://github.com/RobinPerris/DarkUI
- Author: Robin Perris
- License: MIT (full text in `src/DarkUI/LICENSE`)
- Changes:
  - an SDK-style `DarkUI.csproj` so it builds with the .NET 8 SDK;
  - a modified palette in `Config/Colors.cs` (near-black theme, red selection);
  - per-window scaling: each window says its zoom (`IZoomHost` in `Config/Consts.cs`) and the controls size their scrollbars, check boxes and headers from it;
  - fixes and speed-ups in the controls kept: list view (one-pass `SetItems`, selection after rows are removed, cached fonts), scroll bars (no negative scroll, wheel ignored when nothing scrolls, arrow-button repeat), cached arrow images in scroll bars, spinners and combo boxes, hover detection in buttons and check boxes, check-box sizing, timer disposal;
  - only what the editor uses is kept: the docking system, tree view, dropdown list, radio button, group box, separator, title, status/tool/menu strips, context menu, renderers, collections, extensions, the Win32 helpers and their icons were removed.

## References (nothing copied)

- **Soulbrandt**, https://github.com/JonathanDC64/Soulbrandt (MIT): the program this editor is made for. Not included here.
- **DeS-SaveEdit** by Wulf2k, https://github.com/Wulf2k/DeS-SaveEdit: used as a reference for where fields sit in a character file. It has no license file, so none of its code is used; the editor and the offsets table in `docs/SAVE-FORMAT.md` are written independently and checked against real Soulbrandt saves.
- **Mugen Monkey** Demon's Souls planner, https://www.mugenmonkey.com/demonssouls: visual inspiration only.

## Data

A few numbers are built into the editor because the game keeps them in its program, not in its data tables. They are public wiki facts, checked against real save files: the stamina each Endurance level gives (`src/SaveEditor/DesCurves.cs`, Japanese Seesaa Demon's Souls wiki; it also matches what the game's program computes), the Intelligence and Faith levels that earn spell slots (`src/SaveEditor/DesSave.cs`, Fextralife; also matches the game's program), the item burden and equip load limits (70 + 2 x Vitality, 29 + Endurance) and the effects of rings, catalysts and soul form on HP, MP and those limits. Only facts are used; no wiki text is reproduced.

## Game content

*Demon's Souls* and its item and spell names belong to their owners. This repository and its releases contain no game data. `names.json` and `gamedata.json` (upgrade limits, durability, weights, class starting stats, spell slot costs and sort order, armor body types, item flags, the HP and MP curves) are generated locally, on first run, from the user's own copy of the game, and the editor does not run without one.
