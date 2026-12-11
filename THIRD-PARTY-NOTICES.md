# Third-party notices

## DarkUI (included in `src/DarkUI`)

- Source: https://github.com/RobinPerris/DarkUI
- Author: Robin Perris
- License: MIT (full text in `src/DarkUI/LICENSE`)
- Changes: an SDK-style `DarkUI.csproj` so it builds with the .NET 8 SDK, and a modified palette in `Config/Colors.cs` (near-black theme, red selection). Everything else is as upstream.

## References (nothing copied)

- **Soulbrandt**, https://github.com/JonathanDC64/Soulbrandt (MIT): the program this editor is made for. Not included here.
- **DeS-SaveEdit** by Wulf2k, https://github.com/Wulf2k/DeS-SaveEdit: used as a reference for where fields sit in a character file. It has no license file, so none of its code is used; the editor and the offsets table in `docs/SAVE-FORMAT.md` are written independently and checked against real Soulbrandt saves.
- **Mugen Monkey** Demon's Souls planner, https://www.mugenmonkey.com/demonssouls: visual inspiration only.

## Data

`data/weapon-max-levels.json` holds numbers (maximum upgrade level per weapon family and path) compiled from the Fextralife and wikidot Demon's Souls wikis. Spell slot costs in `src/SaveEditor/DesSave.cs` come from the Fextralife wiki. Only facts are used; no wiki text is reproduced. The wikidot wiki is licensed CC BY-SA 3.0; the Fextralife wiki asserts its own terms.

## Game content

*Demon's Souls* and its item and spell names belong to their owners. This repository contains no game data; `names.json` is generated locally, on first run, from the user's own copy of the game.

The class starting stats and the spell slot breakpoints (Intelligence and Faith) in `src/SaveEditor/DesSave.cs` also come from the Fextralife wiki and were checked against real save files. Only the numbers are used.
