# Character file layout (Soulbrandt `USER.DAT`)

Notes from reading and editing real Soulbrandt 0.2.1 saves (USA, `BLUS30443`). Offsets are from the start of the file. The file is **0x40000 bytes, big-endian**, and the first word is `0x00000019` for a character (the slot list `04USER.DAT` is a different file and is refused).

Where a field matches what Wulf2k's [DeS-SaveEdit](https://github.com/Wulf2k/DeS-SaveEdit) documents, that is noted; the table was written independently and checked on real saves. "(?)" marks anything I have not confirmed.

## Character

| Offset | Size | Field |
|---|---|---|
| `0x04` / `0x05` | byte | world / block (where the character is) |
| `0x50` / `0x54` / `0x58` | 3 × u32 | HP: current, maximum now, base maximum (see "Max HP, MP and stamina" below) |
| `0x5C` / `0x60` / `0x64` | 3 × u32 | MP: current, maximum now, base maximum |
| `0x6C` / `0x70` / `0x74` | 3 × u32 | stamina: current, maximum, base maximum (a played co-op save has 63, 97, 97; a rested character shows the same number three times) |
| `0x7C + 8·i` and `+4` | 2 × u32 | stat *i*, stored twice (base, current). Order: VIT, INT, END, STR, DEX, MAG, FAI, LCK |
| `0xBC` | u32 | souls held |
| `0xC8` | u32 | soul memory (see below) |
| `0xCC` | u32 | levels bought |
| `0xD4` | 16 × u16 | name, UTF-16BE, zero padded |
| `0xF6` | byte | body type (0 = female) |
| `0xFB` | byte | starting class |

Soul memory is not documented anywhere I could find for Demon's Souls (the term is from Dark Souls II, where it is the total souls ever acquired and drives matchmaking; Demon's Souls matches by soul level). In real saves it looks like the same thing: a fresh character has it equal to the souls held (116 and 116), and a played Barbarian from level 9 to 21 has 25,794, more than the 19,677 souls those 12 levels cost plus the 1,108 held. Because nothing confirms the game reads it, the editor leaves it unchanged in the file and only shows what it would be at the edited level (loaded value plus or minus the cost of the level change, which can go below 0). This is an inference from saves, not verified in the game.

Souls to go from level n to n+1, the same for every class: 673, 690, 707, 724, 741, 758, 775, 793, 811, 829, 847 for n = 1 to 11, and from n = 12 up 0.02x³ + 3.06x² + 105.6x − 895 with x = n + 1, rounded. This matches the published table for levels 12 to 200 and its total of 3,506,802 souls from level 1 to 120.

Soul level = sum of the eight stats − 80. Levels bought = level − the class's starting level. Starting levels: Soldier 6, Knight 4, Hunter 6, Priest 6, Magician 6, Wanderer 6, Barbarian 9, Thief 9, Temple Knight 4, Royalty 1. The editor keeps both stat copies and "levels bought" consistent.

## Equipment

| Offset | Field |
|---|---|
| `0x238` | 18 × u32: the index field (record `+0xC`) of the inventory record equipped in each slot (`0xFFFFFFFF` = none). Not the record's place in the table: in a played character's table they differ |
| `0x28C` | 18 × u32: item id of each equipped slot (slot 10 holds the hair id; leave it alone) |

Slots: 0 left hand 1, 1 right hand 1, 2 right hand 2, 3 left hand 2, 4/5 arrows and bolts, 6 head, 7 chest, 8 hands, 9 legs, 11 and 12 rings (12 is inferred), 13 to 17 quick items (the game has five; a co-op sample had an item in slot 17, the ids array holds 18 entries, and the pointer array continues past slot 17 with other fields the editor leaves alone).

An empty slot holds a real "No Equipment" item, not a blank: weapon 100300, head 101700, chest 201700, hands 301500, legs 401500. A blank armor slot makes the character invisible.

## Inventory

| Offset | Field |
|---|---|
| `0x2D4` | record count (mirrored at `0x10360`). Not a prefix length: a table the game wrote has unused records (category `0xFFFFFFFF`) among the used ones and used records after the count, so the editor reads all 2048 places; a PS3 sample also had a count (22) and a mirror (55) that disagree with the 48 used records. On saving, the editor writes the used records one after another, renumbers them, and clears the rest |
| `0x2DC` + `0x20·n` | records, 0x20 bytes each, 2048 places |
| `0x10364` + `8·n` | durability pair for record *n*: the whole number, then tenths (so 349.8 is 349, 8). A weapon or armor piece can hold at most the `durabilityMax` of its row in the game's parameter tables (`equipparamweapon.param`, `equipparamprotector.param`); the editor reads them from the user's own game into `gamedata.json` (see `GameData.cs`); the file is not shipped. A pair above that maximum shows in the game as, for example, 999/300 |

Record: `+0` category, `+4` item id, `+8` count, `+0xC` index, `+0x10` u16 misc, `+0x12` u16 index, `+0x14` u32 misc (`0x01000000` for new records). Categories: `0x00000000` weapon, `0x10000000` armor, `0x20000000` ring, `0x40000000` item. Items appear in the order they were picked up; the in-game menu has Rearrange and Auto sort.

Weapon ids: family = id / 100. Within a family the offset 0 to 10 is the normal path (+0 to +10), and other paths use `10·path + level`. Which levels a character can really have comes from the game's tables (`GameData.cs`): a weapon row's `materialSetId` names the recipe that makes it from the row before, and a level counts when that recipe is a smith's upgrade (not the base row's own recipe, no weapon in it, and not one weapon's own demon-soul trade). Mace, Morning Star and Iron Knuckles keep their Crushing path at offsets 1 to 5 and their normal path at 21 to 30.

## Stockpile (Thomas's storage box)

| Offset | Field |
|---|---|
| `0x14BEC` + `0x14·n` | 2048 entries of 20 bytes (to `0x1EBEC`) |
| `0x1EBEC` | one counter word after the table (502 beside 480 entries in a PS3 save, 13 beside 3 in a game-written co-op save: not proven to be the entry count or a prefix length; the editor only ever raises it) |

Entry, as five big-endian u32: `category | id` in one word (the category in the top four bits, as in the inventory); sort key (high 16 bits) and handle (low 16); the stack count in 10 bits (its low 8 in the top byte, its high 2 on the top of the second byte, which is otherwise `0x21`: an arrow stack of 999 is `E7E10000`); durability whole number; durability tenths. A removed entry is `FFFFFFFF FFFFFFFF <leftover count> FFFFFFFF 0`; one never used is `FFFFFFFF FFFFFFFF 0 FFFFFFFF 0`. The game keeps the used entries at the front and leaves the removed ones behind them. Stacks hold 99 items; ammo 999 in the box and 99 carried. Found by looking for known weapon ids in a PS3 "all items" save (480 entries: 308 weapons, 72 armor, 26 rings, 74 items) and checked against a game-written save; not yet checked in the game after an edit.

## Spells

| Offset | Field |
|---|---|
| `0x102E0` | magic slot total |
| `0x102E4`, `0x102E8`, `0x102EC` | (?), and two counters. Written as "slots used" then "spells memorized"; the order is not proven |
| `0x102F0` | 7 × u32 memorized magic spell ids (`0xFFFFFFFF` = empty) |
| `0x1030C` | miracle slot total |
| `0x10310`, `0x10314`, `0x10318` | same layout as the magic counters |
| `0x1031C` | 5 × u32 memorized miracle ids |
| `0x143E8` | learned-list count |
| `0x143EC` + `0x10·n` | learned records: status, spell id, sort key, 0 |

A record's status is `1` for "not learned" (the first eleven spells every character has) and `3` for learned. A spell can be memorized while its record still says `1`: a Royalty character starts with Soul Arrow memorized and its record is `1`. So "known" means status `3` or memorized. The memorized lists are per spell, not per slot. Slot costs are on the wiki, not in the file. Unused learned records are `0, 0xFFFFFFFF, 0xFFFFFFFF, 0`.

Spell ids: magic 1000 to 1021, miracles 2000 to 2011. The sort key is the game's menu grouping (for example Soul Arrow 1, Flame Toss 11, Fire Spray 12, Enchant Weapon 21, Protection 31, Cloak 51, Water Veil 52, Demon's Prank 53).

## Tendency

| Offset | Field |
|---|---|
| `0x1EBF0` | character tendency (float) |
| `0x1EBF8 + 8·i` | world tendency *i*, stored twice (float). Order: Nexus, 1-x Boletarian Palace, 4-x Shrine of Storms, 3-x Tower of Latria, 5-x Valley of Defilement, 2-x Stonefang Tunnel |

Positive is white, negative is black. The range and scale are not confirmed.

## Two generations

The game writes each character to a numbered file and keeps the previous generation (`USER.DAT` and `2USER.DAT`, `102USER.DAT` and `202USER.DAT`, and so on). It loads the newer one and deletes the oldest on the next save. The slot-list files (`04USER.DAT`, `204USER.DAT`) are refreshed by the game when it saves a character, so an edit shows its old level in the list until you load and save once in game.

## Max HP, MP and stamina

These are stored as fixed numbers and the game does not recalculate them when it loads a save (editing only the stats leaves them stale: a Vitality 40 character kept the HP of its old Vitality). Resistances, defense, attack ratings and the equip and item burdens are not stored anywhere in the file; the game works those out live, so changing stats updates them.

Base values by stat level (`DesCurves.cs`): HP by Vitality and MP by Intelligence come from the game's stat-growth table (`CalcCorrectGraph` rows 100 and 101, read into `gamedata.json`); stamina by Endurance (8-99, 160 from Endurance 40 up) is the Seesaa Demon's Souls wiki's table, which matches what the game program works out: round(80 + 80 x (Endurance / 40)^1.4). Checked against 16 values from real saves, all exact.

The maximum now (`0x54`, `0x60`) follows the base:
- HP in body form is the base. In soul form it is `floor(base x f)`, f being the tendency factor (0.405, 0.4275, 0.45, 0.475 or 0.5), times 1.4 with a Cling Ring on. The editor reads f back from the loaded file instead of working it out from the tendencies.
- MP is `floor(base x gear)`: x1.2 Silver Coronet, x1.2 Silver Catalyst and x0.5 Insanity Catalyst (in any hand slot).
- Stamina has no modifiers: the editor writes the curve value to both `0x70` and `0x74`.
- Current HP, MP and stamina (`0x50`, `0x5C`, `0x6C`) are filled up when their maximum changes, else left as they were.
