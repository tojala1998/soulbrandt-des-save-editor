using System.Buffers.Binary;
using System.Text;

namespace SaveEditor;

// Reader/writer for Demon's Souls character files (USER.DAT) as Soulbrandt stores them.
// Offsets verified on real Soulbrandt saves. Mirrors editor/core.js (which has the tests).
public class Item
{
    public int OldIndex = -1;
    public uint Cat, Id, Count, Idx1;
    public ushort Misc1, Idx2;
    public uint Misc2 = 0x01000000;
    public uint[] Dur = new uint[2];
    public bool IsNew;
    public bool FromPick;   // made only because a slot dropdown chose it; dropped again if the slot is changed before saving
    public Item Copy() { var c = (Item)MemberwiseClone(); c.Dur = (uint[])Dur.Clone(); return c; }
}

public class Spell
{
    // Status values seen in real saves: 1 = not learned (the first 11 spells of every character), 3 = learned (Soul Arrow on a character created in game).
    // The reference editor names 0 Unavailable, 1 Unknown, 2 Known, 3 Memorized, but a played character shows 3 on a spell that is learned, and memorizing is a separate slot table.
    public static readonly string[] StatusNames = { "Unavailable", "Not learned", "Status 2 (unverified)", "Learned" };
    public uint Status = 3, Id, Sort, Misc2;
    public bool IsNew;
    public bool FromPick;   // learned only because memorizing it needed it; undone if it is not memorized any more when you save
    public uint OrigStatus; // the status the record had before that
    public Spell Copy() => (Spell)MemberwiseClone();
}

public class DesSave
{
    public const int Size = 0x40000;
    // World-tendency slots in file order (confirmed from the reference editor: Nexus, W1, W4, W3, W5, W2; the 7th slot is unused there)
    public static readonly string[] TendNames = { "Nexus", "1-x Boletarian Palace", "4-x Shrine of Storms", "3-x Tower of Latria", "5-x Valley of Defilement", "2-x Stonefang Tunnel", "(7th slot, unused by the game?)" };
    public static readonly string[] StatNames = { "Vitality", "Intelligence", "Endurance", "Strength", "Dexterity", "Magic", "Faith", "Luck" };
    public static readonly string[] ClassNames = { "Soldier", "Knight", "Hunter", "Priest", "Magician", "Wanderer", "Barbarian", "Thief", "Temple Knight", "Royalty" };
    // Starting stats per class come from the game's character table (GameData.ClassStats). Each row sums to 80 + the class's starting level.
    public int ClassMin(int stat) => Cls < GameData.ClassStats.Length ? GameData.ClassStats[Cls][stat] : 1;
    // category code in the file -> (key in names.json, label)
    public static readonly (uint Code, string Key, string Label)[] Cats =
    {
        (0x00000000, "weapons", "Weapon"), (0x10000000, "armor", "Armor"),
        (0x20000000, "accessories", "Ring"), (0x40000000, "goods", "Item")
    };

    const int OffHpCur = 0x50, OffHpMax = 0x54, OffHpBase = 0x58, OffMpCur = 0x5C, OffMpMax = 0x60, OffMpBase = 0x64;
    // Stamina: current, maximum, base maximum (a played co-op save has 63, 97, 97; a rested one has the same number three times).
    const int OffStaminaCur = 0x6C, OffStaminaMax = 0x70, OffStaminaBase = 0x74;
    const int OffKind = 0, OffWorld = 4, OffBlock = 5, OffStats = 0x7C, OffSouls = 0xBC, OffSoulMem = 0xC8, OffBought = 0xCC,
        OffName = 0xD4, NameChars = 16, OffBody = 0xF6, OffCls = 0xFB, OffEquipPtr = 0x238, EquipPtrCount = 18, OffEquipId = 0x28C,
        OffInvCount = 0x2D4, OffInv = 0x2DC, InvMax = 0x800, OffInvMirror = 0x10360, OffDur = 0x10364,
        OffTendChar = 0x1EBF0, OffTendAreas = 0x1EBF8, TendAreaCount = 7,
        OffSpellSlots = 0x102E0, OffMiracleSlots = 0x1030C, OffSpellCount = 0x143E8, OffSpells = 0x143EC, OffMemMagic = 0x102F0, OffMemMiracle = 0x1031C;
    public const int SpellMax = 40;
    public const uint EmptyPtr = 0xFFFFFFFF;

    public byte[] Orig;
    public string Name;
    public int Cls, Body;
    public int[] Stats = new int[8];
    public uint Souls, SoulMem, Bought;
    uint loadedHpCur, loadedHpMax, loadedHpBase, loadedMpCur, loadedMpMax, loadedMpBase, loadedStaminaCur, loadedStaminaMax;   // the bars as the file had them
    bool loadedCling;                                                                                       // Cling Ring on when it was loaded
    public int World, Block;
    public float TendChar;
    public float[] TendAreas = new float[TendAreaCount];
    public uint[] EquipPtr = new uint[EquipPtrCount];   // as loaded (record numbers)
    public Item[] Equip = new Item[EquipPtrCount];        // what is equipped now (edit this)
    public List<Item> Items = new();
    public List<Spell> Spells = new();
    public uint SpellSlots, MiracleSlots;
    // Memorized spells: one entry per spell in a list (7 magic entries from 0x102F0, 5 miracle entries from 0x1031C), unused entries 0xFFFFFFFF.
    // Next to each list: [total slots][?][slots used][spells memorized]. Seen on a Royalty with Soul Arrow memorized: total 1, ?=0, used 1, count 1 (a Knight with none: 1,0,0,0).
    // Which of the last two words is "used" and which is "count" is not proven (both are 1 in every sample), so they are written used-then-count.
    public List<uint> MemMagic = new(), MemMiracle = new();
    public const int MemMagicMax = 7, MemMiracleMax = 5;
    // Slots earned by a stat (wiki breakpoints; checked against real saves: Int 7 -> 0, Int 12 -> 1, Int 40 -> 6, Faith 8 -> 0, Faith 12 -> 1).
    public static int SlotsFromStat(int stat, bool miracle)
    {
        int[] at = miracle ? new[] { 10, 16, 24, 36 } : new[] { 10, 14, 18, 24, 30, 40 };
        return at.Count(x => stat >= x);
    }
    public static int CostOf(uint id) => GameData.SpellCost.TryGetValue(id, out var c) ? c : 1;   // slot cost, from the game's spell table
    public int SlotsUsed(bool miracle) => (miracle ? MemMiracle : MemMagic).Sum(i => CostOf(i));
    public uint SlotsTotal(bool miracle) => miracle ? MiracleSlots : SpellSlots;
    // The menu sort key the game stores per learned spell (the "Misc1" field in the reference editor): the spell's sortId in the game's spell table
    // (every value seen in real saves matches it: Soul Arrow 1, Flame Toss 11, Fire Spray 12, Enchant Weapon 21, Cloak 51, Heal 1, Evacuate 7 ...).
    public static uint SortOf(uint id) => GameData.SpellSort.TryGetValue(id, out var k) ? k : 99;
    byte[] emptyRecord;

    // ---- Stockpile Thomas's storage box: 2048 entries of 20 bytes, then one counter word. An entry is the category and id in one word (the category in the top
    // four bits), the sort key and a handle (two u16), the stack count (10 bits: the low 8 in the top byte, the high 2 on top of the second byte, which
    // otherwise holds 0x21) and the durability (whole number, tenths). A removed entry is all FFFFFFFF with a leftover count; one never used is
    // FFFFFFFF FFFFFFFF 0 FFFFFFFF 0. Read from a real save; what the counter word means is not proven (see WriteStorage).
    public const int InvLimit = InvMax;   // most inventory records
    public const int OffStorage = 0x14BEC, StorageEntry = 20, StorageMax = 2048, OffStorageWord = OffStorage + StorageMax * StorageEntry;
    public List<Item> Storage = new();
    int storageWord, storageExtent;
    string loadedStorageSig;
    string StorageSig() => string.Join(";", Storage.Select(i => $"{i.Cat:X}:{i.Id}:{i.Count}:{i.Dur[0]}.{i.Dur[1]}:{i.Misc1}:{i.Idx1}"));
    public bool StorageChanged => StorageSig() != loadedStorageSig;
    // "No Equipment": the game's empty hand (a weapon) and its four empty armor pieces. They can be equipped but are just empty slots.
    public const uint NoWeaponId = 100300;
    public static readonly uint[] NoArmorIds = { 101700, 201700, 301500, 401500 };   // head, chest, hands, legs
    public static bool IsNoEquipment(uint cat, uint id) => (cat == 0 && id == NoWeaponId) || (cat == 0x10000000 && Array.IndexOf(NoArmorIds, id) >= 0);

    public static bool IsAmmoId(uint cat, uint id) => cat == 0 && (id / 10000 == 16 || id / 10000 == 17);
    // The most one stack holds: items 99, ammo 99 on the character and 999 in the storage box, everything else 1.
    public static uint StackMax(uint cat, uint id, bool inStorage) => cat == 0x40000000 ? (IsUnique(cat, id) ? 1u : 99u) : IsAmmoId(cat, id) ? (inStorage ? 999u : 99u) : 1u;

    // Items a character only ever has one of: the keys, the quest items, and the items that are used without being used up (Brass Telescope,
    // Nexial Binding, the eye stones). From the game's own item table (GameData.Unique). Demon's Souls are not among them: a character carries one
    // of each per playthrough, so New Game+ can hold two.
    public static bool IsUnique(uint cat, uint id) => cat == 0x40000000 && GameData.Unique.Contains(id);
    // Whether the character already has one somewhere (carried or in Thomas's stockpile).
    public bool HasAny(uint cat, uint id) => Items.Any(x => x.Cat == cat && x.Id == id) || Storage.Any(x => x.Cat == cat && x.Id == id);
    int oldExtent;        // one past the last record or durability slot the loaded file used (the table can have gaps)
    Item[] loadedEquip;   // what was equipped when loaded: a slot left alone keeps its bytes
    uint[] loadedEquipId = new uint[EquipPtrCount];   // the id each of those items had when loaded (upgrading a weapon changes its Id in place)
    DesSave origParsed; byte[] origParsedFrom;        // Orig, parsed once (see Original)

    static uint U32(byte[] b, int o) => BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(o));
    static ushort U16(byte[] b, int o) => BinaryPrimitives.ReadUInt16BigEndian(b.AsSpan(o));
    static float F32(byte[] b, int o) => BitConverter.Int32BitsToSingle((int)U32(b, o));
    static void W32(byte[] b, int o, uint v) => BinaryPrimitives.WriteUInt32BigEndian(b.AsSpan(o), v);
    static void W16(byte[] b, int o, ushort v) => BinaryPrimitives.WriteUInt16BigEndian(b.AsSpan(o), v);
    static void WF(byte[] b, int o, float v) => W32(b, o, (uint)BitConverter.SingleToInt32Bits(v));

    public static DesSave Parse(byte[] bytes)
    {
        if (bytes.Length != Size) throw new InvalidDataException($"Not a character file: expected {Size} bytes, got {bytes.Length}.");
        if (U32(bytes, OffKind) != 0x19) throw new InvalidDataException("Not a character file (first word is not 0x19). The slot list file (04USER.DAT) can't be edited here.");
        var m = new DesSave { Orig = (byte[])bytes.Clone() };
        var sb = new StringBuilder();
        for (int i = 0; i < NameChars; i++) { int c = U16(bytes, OffName + i * 2); if (c == 0) break; sb.Append((char)c); }
        m.Name = sb.ToString();
        m.Cls = bytes[OffCls]; m.Body = bytes[OffBody];
        for (int i = 0; i < 8; i++) m.Stats[i] = (int)U32(bytes, OffStats + 8 * i + 4);
        m.Souls = U32(bytes, OffSouls); m.SoulMem = U32(bytes, OffSoulMem); m.Bought = U32(bytes, OffBought);
        m.World = bytes[OffWorld]; m.Block = bytes[OffBlock];
        m.TendChar = F32(bytes, OffTendChar);
        for (int i = 0; i < TendAreaCount; i++) m.TendAreas[i] = F32(bytes, OffTendAreas + 8 * i);
        for (int i = 0; i < EquipPtrCount; i++) m.EquipPtr[i] = U32(bytes, OffEquipPtr + 4 * i);
        uint n = U32(bytes, OffInvCount);
        if (n > InvMax) throw new InvalidDataException("Inventory count out of range: " + n);
        // The count is not a prefix length. A table the game wrote can have empty records among the used ones and used records after the
        // count (a played character's has both), and a record's number for equipment and durability is its index field, not its place.
        // So every record is read; past the count only ones that look like real items are taken.
        var live = new HashSet<int>(); int extent = (int)n;
        for (int i = 0; i < InvMax; i++)
        {
            int o = OffInv + i * 0x20;
            if (o + 0x20 > OffInvMirror) break;
            uint cat = U32(bytes, o);
            if (cat == 0xFFFFFFFF) continue;
            uint idx1 = U32(bytes, o + 0xC);
            if (i >= n && !((cat == 0 || cat == 0x10000000 || cat == 0x20000000 || cat == 0x40000000) && U32(bytes, o + 4) != 0 && U32(bytes, o + 8) != 0 && idx1 < InvMax)) continue;
            live.Add(i);
            extent = Math.Max(extent, Math.Max(i + 1, (int)Math.Min(idx1 + 1, (uint)InvMax)));
            m.Items.Add(new Item
            {
                OldIndex = i, Cat = cat, Id = U32(bytes, o + 4), Count = U32(bytes, o + 8), Idx1 = idx1,
                Misc1 = U16(bytes, o + 0x10), Idx2 = U16(bytes, o + 0x12), Misc2 = U32(bytes, o + 0x14),
                Dur = idx1 < InvMax ? new[] { U32(bytes, OffDur + (int)idx1 * 8), U32(bytes, OffDur + (int)idx1 * 8 + 4) } : new uint[2]
            });
        }
        m.oldExtent = extent;
        // Older versions of this editor added gear with a durability of 999. That is more than the item can hold (the game shows 999/300), so it is brought back to the item's maximum.
        foreach (var it in m.Items)
            if ((it.Cat == 0 || it.Cat == 0x10000000) && MaxDurability(it.Cat, it.Id) is uint mx && mx > 0 && it.Dur[0] > mx) { it.Dur[0] = mx; it.Dur[1] = 0; }
        for (int i = 0; i < EquipPtrCount; i++) m.Equip[i] = m.EquipPtr[i] == EmptyPtr ? null : m.Items.FirstOrDefault(x => x.Idx1 == m.EquipPtr[i]);
        m.loadedEquip = (Item[])m.Equip.Clone();
        for (int i = 0; i < EquipPtrCount; i++) m.loadedEquipId[i] = m.Equip[i]?.Id ?? 0;
        m.loadedHpCur = U32(bytes, OffHpCur); m.loadedHpMax = U32(bytes, OffHpMax); m.loadedHpBase = U32(bytes, OffHpBase);
        m.loadedMpCur = U32(bytes, OffMpCur); m.loadedMpMax = U32(bytes, OffMpMax); m.loadedMpBase = U32(bytes, OffMpBase);
        m.loadedStaminaCur = U32(bytes, OffStaminaCur); m.loadedStaminaMax = U32(bytes, OffStaminaMax);
        m.loadedCling = m.HasCling();
        m.SpellSlots = U32(bytes, OffSpellSlots); m.MiracleSlots = U32(bytes, OffMiracleSlots);
        for (int i = 0; i < MemMagicMax; i++) { var v = U32(bytes, OffMemMagic + 4 * i); if (v != 0xFFFFFFFF) m.MemMagic.Add(v); }
        for (int i = 0; i < MemMiracleMax; i++) { var v = U32(bytes, OffMemMiracle + 4 * i); if (v != 0xFFFFFFFF) m.MemMiracle.Add(v); }
        uint sn = U32(bytes, OffSpellCount);
        if (sn > 64) throw new InvalidDataException("Spell count out of range: " + sn);
        for (int i = 0; i < sn; i++)
        {
            int so = OffSpells + i * 16;
            m.Spells.Add(new Spell { Status = U32(bytes, so), Id = U32(bytes, so + 4), Sort = U32(bytes, so + 8), Misc2 = U32(bytes, so + 12) });
        }
        // What an unused record looks like in this file: the one after the last, if that is unused, else the first plain empty one.
        int er = -1;
        if (n < InvMax && !live.Contains((int)n)) er = (int)n;
        else for (int i = 0; i < InvMax && er < 0; i++)
        {
            int o = OffInv + i * 0x20;
            if (o + 0x20 > OffInvMirror) break;
            if (!live.Contains(i) && U32(bytes, o) == 0xFFFFFFFF && U32(bytes, o + 4) == 0xFFFFFFFF && U32(bytes, o + 0xC) == 0xFFFFFFFF) er = i;
        }
        // the storage box
        m.storageWord = (int)U32(bytes, OffStorageWord);
        for (int i = 0; i < StorageMax; i++)
        {
            int so = OffStorage + i * StorageEntry; uint a = U32(bytes, so);
            bool pure = a == 0xFFFFFFFF && U32(bytes, so + 4) == 0xFFFFFFFF && U32(bytes, so + 8) == 0 && U32(bytes, so + 12) == 0xFFFFFFFF && U32(bytes, so + 16) == 0;
            if (!pure && a != 0) m.storageExtent = i + 1;
            if (a == 0xFFFFFFFF || a == 0) continue;
            uint cat = a & 0xF0000000, id = a & 0x0FFFFFFF;
            if (!(cat == 0 || cat == 0x10000000 || cat == 0x20000000 || cat == 0x40000000) || id == 0) continue;
            uint w1 = U32(bytes, so + 4), w2 = U32(bytes, so + 8);
            m.Storage.Add(new Item
            {
                OldIndex = i, Cat = cat, Id = id, Idx1 = w1 & 0xFFFF, Misc1 = (ushort)(w1 >> 16),
                Count = (w2 >> 24) | (((w2 >> 22) & 3) << 8), Misc2 = (w2 >> 16) & 0x3F,
                Dur = new[] { U32(bytes, so + 12), U32(bytes, so + 16) }
            });
        }
        m.loadedStorageSig = m.StorageSig();
        if (er >= 0) m.emptyRecord = bytes[(OffInv + er * 0x20)..(OffInv + er * 0x20 + 0x20)];
        else { m.emptyRecord = new byte[0x20]; Array.Fill(m.emptyRecord, (byte)0xFF); W32(m.emptyRecord, 8, 0); W32(m.emptyRecord, 0x14, 0); W32(m.emptyRecord, 0x18, 0); W32(m.emptyRecord, 0x1C, 0); }
        return m;
    }

    public int Level => Stats.Sum() - 80;

    // Souls the game asks for to go from level n to n+1 (the same for every class). Levels 1 to 11 are a short fixed list; from 12 up it is
    // 0.02x^3 + 3.06x^2 + 105.6x - 895 with x = n + 1. Checked against the published table (levels 12 to 200) and its total of 3,506,802 souls for 1 to 120.
    static readonly int[] EarlyCost = { 673, 690, 707, 724, 741, 758, 775, 793, 811, 829, 847 };
    public static long LevelCost(int n)
    {
        if (n < 1) n = 1;
        if (n <= EarlyCost.Length) return EarlyCost[n - 1];
        double x = n + 1;
        return (long)Math.Round(0.02 * x * x * x + 3.06 * x * x + 105.6 * x - 895);
    }
    // Souls it costs to go from level a to level b (negative when b is lower: the souls those levels cost).
    public static long SoulsBetween(int a, int b)
    {
        long sum = 0;
        for (int n = Math.Min(a, b); n < Math.Max(a, b); n++) sum += LevelCost(n);
        return b >= a ? sum : -sum;
    }
    public int ClassStart => Cls < GameData.ClassStats.Length ? GameData.ClassStats[Cls].Sum() - 80 : 1;
    public string ClassName => Cls < ClassNames.Length ? ClassNames[Cls] : "Unknown class";

    // Maximum durability of every weapon and armor row, from the game's tables (GameData).
    // A durability is stored as a whole number and tenths (Dur[0] and Dur[1]); a new item starts at its maximum.
    public static uint MaxDurability(uint cat, uint id) => (cat == 0 ? GameData.DurWeapon : cat == 0x10000000 ? GameData.DurArmor : null)?.GetValueOrDefault(id) ?? 0;

    // ---- item burden
    // What the character carries is limited by weight: 70 + 2 x Vitality (the Vitality table of the game's wiki: 86 at 8, 268 at 99). Everything carried counts
    // (weight x stack size), equipped or not; the equipped weapons and armor also count toward the separate equip burden. Thomas's stockpile has no weight limit. Weights come
    // from the game's tables (GameData). The Ring of Herculean Strength's effect is not included.
    public static bool HasWeights => GameData.Weights.Count > 0;
    public static float WeightOf(uint cat, uint id)
    {
        string k = cat == 0 ? "weapon" : cat == 0x10000000 ? "armor" : cat == 0x20000000 ? "ring" : "item";
        return GameData.Weights.TryGetValue(k, out var d) && d.TryGetValue(id, out var w) ? w : 0f;
    }
    public static float StackWeight(uint cat, uint id, uint count) => WeightOf(cat, id) * count;
    // The Ring of Herculean Strength (id 100+1) raises the item burden limit by 50%, the Ring of Great Strength (id 100) the equip burden limit by 50%. The game
    // shows the result unrounded (Endurance 42 with the ring: 71 x 1.5 = 106.5). The Ring of Uneven Scales (more item burden, less equip burden) has no amount
    // given anywhere and is not counted.
    // Takes an item off every slot it is in, the way the game shows an empty slot: hands get the "No Equipment" weapon,
    // armor slots their "No Equipment" piece, the rest (ammo, rings, quick items) go empty.
    public void Unequip(Item it)
    {
        for (int i = 0; i < Equip.Length; i++)
        {
            if (Equip[i] != it) continue;
            Equip[i] = i < 4 ? CarriedOrNew(0, NoWeaponId) : i >= 6 && i <= 9 ? CarriedOrNew(0x10000000, NoArmorIds[i - 6]) : null;
        }
    }
    Item CarriedOrNew(uint cat, uint id)
    {
        var x = Items.FirstOrDefault(i => i.Cat == cat && i.Id == id);
        if (x == null) { x = NewItem(cat, id, 1); x.FromPick = true; Items.Add(x); }
        return x;
    }

    public bool HasRing(uint id) => Equip.Any(i => IsRing(i, id));
    public int BaseBurden => 70 + 2 * Math.Clamp(Stats[0], 1, 99);
    public int BaseEquipBurden => 29 + Math.Clamp(Stats[2], 1, 99);
    public float BurdenRingBonus => MaxBurden - BaseBurden;           // what the Ring of Herculean Strength adds
    public float EquipRingBonus => MaxEquipBurden - BaseEquipBurden;  // what the Ring of Great Strength adds
    public float MaxBurden => BaseBurden * (HasRing(101) ? 1.5f : 1f);
    // Item burden is everything the character carries, equipped gear, ammo and rings included (checked against the game's own Item Burden figure).
    public float Burden() => Items.Sum(i => StackWeight(i.Cat, i.Id, i.Count));
    // Equip burden (the second limit): the weight of the weapons and armor that are equipped (not rings, arrows, bolts or items), against 29 + Endurance.
    // The game lets you wear more than that, but past the limit the character cannot sprint and rolling staggers.
    public float MaxEquipBurden => BaseEquipBurden * (HasRing(100) ? 1.5f : 1f);
    public float EquipBurden() => Equip.Where(i => i != null && (i.Cat == 0 || i.Cat == 0x10000000) && !IsAmmoId(i.Cat, i.Id)).Distinct().Sum(i => WeightOf(i.Cat, i.Id));

    public static Item NewItem(uint cat, uint id, uint count)
    {
        bool gear = cat == 0 || cat == 0x10000000;
        uint max = gear ? MaxDurability(cat, id) : 0;
        return new Item { Cat = cat, Id = id, Count = count, IsNew = true, Dur = gear ? new uint[] { max > 0 ? max : 999, 0 } : new uint[] { 0, 0 } };
    }

    // ---- max HP, MP and stamina
    // The save keeps these bars as fixed numbers and the game does not work them out again when it loads, so the editor writes them.
    // Base values come from DesCurves (the game's tables). The bar maxima then follow the form and gear, as the planner and real saves show:
    //  - Body form: max HP is the base. Soul form: base x the character tendency factor (0.405 to 0.5) x 1.4 with the Cling Ring.
    //    The tendency factor is not worked out from the tendencies here; it is read back from the loaded file (the one candidate that reproduces its numbers).
    //  - Max MP is the base x 1.2 for a Silver Coronet, x 1.2 for a Silver Catalyst and x 0.5 for an Insanity Catalyst (any hand slot), rounded down.
    //  - Stamina has no modifiers: the maximum (0x70) and base (0x74) are both the curve value. Current HP, MP and stamina are filled up when their maximum
    //    changes, else left as they were. VitalValues.Stamina is the maximum.
    public readonly record struct VitalValues(uint HpCur, uint HpMax, uint HpBase, uint MpCur, uint MpMax, uint MpBase, uint Stamina);
    static readonly decimal[] SoulFormFactors = { 0.405m, 0.4275m, 0.45m, 0.475m, 0.5m };

    bool HasCling() => Equip.Length > 12 && (IsRing(Equip[11], 113) || IsRing(Equip[12], 113));
    static bool IsRing(Item it, uint id) => it != null && it.Cat == 0x20000000 && it.Id == id;

    public VitalValues Vitals()
    {
        uint hpBase = (uint)DesCurves.MaxHp(Stats[0]), mpBase = (uint)DesCurves.MaxMp(Stats[1]), stamina = (uint)DesCurves.MaxStamina(Stats[2]);
        // HP: which form the file was in, and its tendency factor
        decimal oldCling = loadedCling ? 1.4m : 1m, factor = 1m;
        bool body = loadedHpBase == 0 || loadedHpMax >= loadedHpBase;
        if (!body)
        {
            // The file's maximum may date from before the Cling Ring was put on or taken off, so try the ring both ways (the loaded gear first).
            decimal? hit = null;
            foreach (var c in new[] { oldCling, loadedCling ? 1m : 1.4m })
            {
                foreach (var t in SoulFormFactors) if (Math.Floor(loadedHpBase * t * c) == loadedHpMax) { hit = t; break; }
                if (hit != null) break;
            }
            factor = hit ?? (decimal)loadedHpMax / (loadedHpBase * oldCling);
        }
        uint hpMax = body ? hpBase : (uint)Math.Floor(hpBase * factor * (HasCling() ? 1.4m : 1m));
        // MP: gear
        decimal mult = 1m;
        if (Equip.Length > 6 && Equip[6] is Item head && head.Cat == 0x10000000 && head.Id == 100100) mult *= 1.2m;
        for (int i = 0; i < 4; i++)
            if (Equip[i] is Item w && w.Cat == 0)
            {
                if (w.Id / 100 == 901) mult *= 1.2m;        // Silver Catalyst
                else if (w.Id / 100 == 902) mult *= 0.5m;   // Insanity Catalyst
            }
        uint mpMax = (uint)Math.Floor(mpBase * mult);
        uint hpCur = hpMax != loadedHpMax ? hpMax : loadedHpCur, mpCur = mpMax != loadedMpMax ? mpMax : loadedMpCur;
        return new VitalValues(hpCur, hpMax, hpBase, mpCur, mpMax, mpBase, stamina);
    }

    // A full copy for the undo history. Items are new objects, and what is equipped (now, and as loaded) points at the copies, so the copy
    // saves exactly as this one would. The original file's bytes and its parsed form are shared: nothing changes them.
    public DesSave Snapshot()
    {
        var c = (DesSave)MemberwiseClone();
        var map = new Dictionary<Item, Item>(ReferenceEqualityComparer.Instance);
        Item Copy(Item it) { if (it == null) return null; if (!map.TryGetValue(it, out var n)) map[it] = n = it.Copy(); return n; }
        c.Stats = (int[])Stats.Clone(); c.TendAreas = (float[])TendAreas.Clone(); c.EquipPtr = (uint[])EquipPtr.Clone();
        c.Items = Items.Select(Copy).ToList(); c.Storage = Storage.Select(Copy).ToList();
        c.Equip = Equip.Select(Copy).ToArray(); c.loadedEquip = loadedEquip?.Select(Copy).ToArray();
        c.loadedEquipId = (uint[])loadedEquipId.Clone();
        c.Spells = Spells.Select(s => s.Copy()).ToList(); c.MemMagic = new(MemMagic); c.MemMiracle = new(MemMiracle);
        return c;
    }

    public byte[] Serialize()
    {
        var o = (byte[])Orig.Clone();
        int lvl = 0;
        for (int i = 0; i < 8; i++)
        {
            uint s = (uint)Math.Clamp(Stats[i], 1, 99); lvl += (int)s;
            W32(o, OffStats + 8 * i, s); W32(o, OffStats + 8 * i + 4, s);
        }
        lvl -= 80;
        W32(o, OffBought, (uint)Math.Max(0, lvl - ClassStart));
        W32(o, OffSouls, Math.Min(Souls, 999999999u));
        W32(o, OffSoulMem, U32(Orig, OffSoulMem));   // soul memory is never changed in the file: SoulMem is only the estimate the window shows
        var v = Vitals();
        W32(o, OffHpCur, v.HpCur); W32(o, OffHpMax, v.HpMax); W32(o, OffHpBase, v.HpBase);
        W32(o, OffMpCur, v.MpCur); W32(o, OffMpMax, v.MpMax); W32(o, OffMpBase, v.MpBase);
        W32(o, OffStaminaCur, v.Stamina != loadedStaminaMax ? v.Stamina : loadedStaminaCur);
        W32(o, OffStaminaMax, v.Stamina); W32(o, OffStaminaBase, v.Stamina);
        o[OffCls] = (byte)Cls;
        for (int i = 0; i < NameChars; i++) W16(o, OffName + i * 2, i < (Name ?? "").Length ? (ushort)Name[i] : (ushort)0);
        WF(o, OffTendChar, TendChar);
        for (int i = 0; i < TendAreaCount; i++) { WF(o, OffTendAreas + 8 * i, TendAreas[i]); WF(o, OffTendAreas + 8 * i + 4, TendAreas[i]); }
        uint oldCount = U32(Orig, OffInvCount);
        int n = Items.Count;
        if (n > InvMax) throw new InvalidOperationException("Too many items (max " + InvMax + ").");
        for (int i = 0; i < Math.Min(InvMax, Math.Max(n, Math.Max((int)oldCount, oldExtent))); i++)
        {
            int ro = OffInv + i * 0x20;
            if (i < n)
            {
                var it = Items[i];
                W32(o, ro, it.Cat); W32(o, ro + 4, it.Id); W32(o, ro + 8, it.Count); W32(o, ro + 0xC, (uint)i);
                W16(o, ro + 0x10, it.Misc1); W16(o, ro + 0x12, (ushort)i); W32(o, ro + 0x14, it.Misc2);
                W32(o, ro + 0x18, 0); W32(o, ro + 0x1C, 0);
                W32(o, OffDur + i * 8, it.Dur[0]); W32(o, OffDur + i * 8 + 4, it.Dur[1]);
            }
            else
            {
                Array.Copy(emptyRecord, 0, o, ro, 0x20);
                W32(o, OffDur + i * 8, 0); W32(o, OffDur + i * 8 + 4, 0);
            }
        }
        W32(o, OffInvCount, (uint)n); W32(o, OffInvMirror, (uint)n);
        for (int i = 0; i < EquipPtrCount; i++)
        {
            int k = Equip[i] == null ? -1 : Items.IndexOf(Equip[i]);
            // The loaded id word is kept only for the same item with the same id (an upgrade changes Id in place); anything else gets the item's id.
            if (k >= 0) { W32(o, OffEquipPtr + 4 * i, (uint)k); W32(o, OffEquipId + 4 * i, Equip[i] == loadedEquip[i] && Equip[i].Id == loadedEquipId[i] ? U32(Orig, OffEquipId + 4 * i) : Equip[i].Id); }
            else if (EquipPtr[i] != EmptyPtr) { W32(o, OffEquipPtr + 4 * i, EmptyPtr); W32(o, OffEquipId + 4 * i, EmptyPtr); }
        }
        if (StorageChanged) WriteStorage(o);
        W32(o, OffSpellSlots, SpellSlots); W32(o, OffMiracleSlots, MiracleSlots);
        var origP = Original();
        if (!origP.MemMagic.SequenceEqual(MemMagic) || !origP.MemMiracle.SequenceEqual(MemMiracle))
        {
            if (MemMagic.Count > MemMagicMax || MemMiracle.Count > MemMiracleMax) throw new InvalidOperationException("Too many memorized spells.");
            for (int i = 0; i < MemMagicMax; i++) W32(o, OffMemMagic + 4 * i, i < MemMagic.Count ? MemMagic[i] : 0xFFFFFFFF);
            for (int i = 0; i < MemMiracleMax; i++) W32(o, OffMemMiracle + 4 * i, i < MemMiracle.Count ? MemMiracle[i] : 0xFFFFFFFF);
            W32(o, OffSpellSlots + 8, (uint)SlotsUsed(false)); W32(o, OffSpellSlots + 12, (uint)MemMagic.Count);
            W32(o, OffMiracleSlots + 8, (uint)SlotsUsed(true)); W32(o, OffMiracleSlots + 12, (uint)MemMiracle.Count);
        }
        uint oldSn = U32(Orig, OffSpellCount);
        if (Spells.Count > SpellMax) throw new InvalidOperationException("Too many spells (max " + SpellMax + ").");
        for (int i = 0; i < Math.Max(Spells.Count, (int)oldSn); i++)
        {
            int so = OffSpells + i * 16;
            if (i < Spells.Count) { var s = Spells[i]; W32(o, so, s.Status); W32(o, so + 4, s.Id); W32(o, so + 8, s.Sort); W32(o, so + 12, s.Misc2); }
            else { W32(o, so, 0); W32(o, so + 4, 0xFFFFFFFF); W32(o, so + 8, 0xFFFFFFFF); W32(o, so + 12, 0); }
        }
        W32(o, OffSpellCount, (uint)Spells.Count);
        return o;
    }

    public static Func<uint, string> SpellNamer = id => id.ToString();
    static string SpellName(uint id) => SpellNamer(id);

    // Human-readable list of what differs from the file as loaded.
    // Writes the storage box the way the game keeps it when something is taken out: the entries one after another from the start, the rest empty.
    // The counter word after the table is only ever raised (to the number of entries): it was 502 beside 480 entries in a PS3 save and 13 beside 3 in a
    // game-written co-op save, so it is neither the entry count nor a prefix length that can be said for sure, and a too-high value is the safer mistake.
    void WriteStorage(byte[] o)
    {
        if (Storage.Count > StorageMax) throw new InvalidOperationException("The storage box is full (max " + StorageMax + ").");
        var handles = new HashSet<uint>();
        foreach (var it in Storage) { if (it.IsNew || !handles.Add(it.Idx1)) it.Idx1 = uint.MaxValue; }
        uint next = handles.Count == 0 ? 0 : handles.Max() + 1;
        foreach (var it in Storage) if (it.Idx1 == uint.MaxValue) it.Idx1 = Math.Min(65535u, next++);
        int ext = Math.Max(Storage.Count, storageExtent);
        for (int i = 0; i < Math.Min(StorageMax, ext); i++)
        {
            int so = OffStorage + i * StorageEntry;
            if (i < Storage.Count)
            {
                var it = Storage[i]; uint c = Math.Min(it.Count, 1023u);
                W32(o, so, it.Cat | it.Id); W32(o, so + 4, ((uint)it.Misc1 << 16) | (it.Idx1 & 0xFFFF));
                W32(o, so + 8, ((c & 0xFF) << 24) | (((c >> 8) & 3) << 22) | ((it.Misc2 == 0 ? 0x21u : it.Misc2) << 16));
                W32(o, so + 12, it.Dur[0]); W32(o, so + 16, it.Dur[1]);
            }
            else { W32(o, so, 0xFFFFFFFF); W32(o, so + 4, 0xFFFFFFFF); W32(o, so + 8, 0); W32(o, so + 12, 0xFFFFFFFF); W32(o, so + 16, 0); }
        }
        W32(o, OffStorageWord, (uint)Math.Max(storageWord, Storage.Count));
    }

    // The file as loaded, parsed once. Orig is not edited after loading, but the field can be pointed at other bytes (the version history does), so the
    // cached copy is tied to the array it came from. Read only: nothing may change the returned object.
    DesSave Original()
    {
        if (origParsed == null || !ReferenceEquals(origParsedFrom, Orig)) { origParsed = Parse(Orig); origParsedFrom = Orig; }
        return origParsed;
    }

    // Each record keyed by its place in the loaded table (OldIndex). Places are unique within one parse; the first one wins anyway, as FirstOrDefault did.
    static Dictionary<int, Item> ByOldIndex(List<Item> list)
    {
        var d = new Dictionary<int, Item>(list.Count);
        foreach (var it in list) d.TryAdd(it.OldIndex, it);
        return d;
    }

    public List<string> Changes(Func<Item, string> itemName)
    {
        var o = Original(); var c = new List<string>();
        if (o.Name != Name) c.Add($"Name: {o.Name} -> {Name}");
        if (o.Cls != Cls) c.Add($"Class: {o.ClassName} -> {ClassName}");
        for (int i = 0; i < 8; i++) if (o.Stats[i] != Stats[i]) c.Add($"{StatNames[i]}: {o.Stats[i]} -> {Stats[i]}");
        if (o.Level != Level) c.Add($"Soul Level: {o.Level} -> {Level}");
        if (o.Souls != Souls) c.Add($"Souls: {o.Souls:N0} -> {Souls:N0}");
        // (Soul memory is not listed: it is never written to the file.)
        if (o.TendChar != TendChar) c.Add($"Character tendency: {o.TendChar:0.##} -> {TendChar:0.##}");
        for (int i = 0; i < TendAreaCount; i++) if (o.TendAreas[i] != TendAreas[i]) c.Add($"{TendNames[i]} tendency: {o.TendAreas[i]:0.##} -> {TendAreas[i]:0.##}");
        var vt = Vitals();
        bool vitalsChanged = vt.HpMax != o.loadedHpMax || vt.MpMax != o.loadedMpMax || vt.Stamina != o.loadedStaminaMax;
        var nowItems = new HashSet<int>(Items.Select(x => x.OldIndex));
        var oldItems = ByOldIndex(o.Items);
        foreach (var it in o.Items) if (!nowItems.Contains(it.OldIndex)) c.Add("Removed: " + itemName(it));
        foreach (var it in Items)
        {
            if (it.IsNew) c.Add($"Added: {itemName(it)} x{it.Count}");
            else { var old = oldItems.GetValueOrDefault(it.OldIndex); if (old != null && old.Count != it.Count) c.Add($"Count: {itemName(it)} {old.Count} -> {it.Count}"); if (old != null && old.Id != it.Id) c.Add($"Changed: {itemName(old)} -> {itemName(it)}"); }
        }
        if (o.SpellSlots != SpellSlots) c.Add($"Spell slots: {o.SpellSlots} -> {SpellSlots}");
        if (o.MiracleSlots != MiracleSlots) c.Add($"Miracle slots: {o.MiracleSlots} -> {MiracleSlots}");
        var nowSpells = new HashSet<uint>(Spells.Select(x => x.Id));
        var oldSpells = new Dictionary<uint, Spell>();
        foreach (var s in o.Spells) oldSpells.TryAdd(s.Id, s);   // the first record of an id, as FirstOrDefault picked
        foreach (var s in o.Spells) if (!nowSpells.Contains(s.Id)) c.Add("Spell removed: " + SpellName(s.Id));
        foreach (var s in Spells) if (!oldSpells.ContainsKey(s.Id)) c.Add("Spell added: " + SpellName(s.Id) + " (" + Spell.StatusNames[Math.Min(s.Status, 3u)] + ")");
        foreach (var s in Spells) { var os = oldSpells.GetValueOrDefault(s.Id); if (os != null && os.Status != s.Status) c.Add($"Spell status: {SpellName(s.Id)} {Spell.StatusNames[Math.Min(os.Status, 3u)]} -> {Spell.StatusNames[Math.Min(s.Status, 3u)]}"); }
        foreach (var id in MemMagic.Concat(MemMiracle)) if (!o.MemMagic.Contains(id) && !o.MemMiracle.Contains(id)) c.Add("Memorized: " + SpellName(id));
        foreach (var id in o.MemMagic.Concat(o.MemMiracle)) if (!MemMagic.Contains(id) && !MemMiracle.Contains(id)) c.Add("No longer memorized: " + SpellName(id));
        var nowStorage = new HashSet<int>(Storage.Select(x => x.OldIndex));
        var oldStorage = ByOldIndex(o.Storage);
        foreach (var it in o.Storage) if (!nowStorage.Contains(it.OldIndex)) c.Add("Stockpile, removed: " + itemName(it) + (it.Count > 1 ? " x" + it.Count : ""));
        foreach (var it in Storage)
        {
            if (it.OldIndex < 0) { c.Add($"Stockpile, added: {itemName(it)}{(it.Count > 1 ? " x" + it.Count : "")}"); continue; }
            var old = oldStorage.GetValueOrDefault(it.OldIndex);
            if (old != null && old.Count != it.Count) c.Add($"Stockpile, count: {itemName(it)} {old.Count} -> {it.Count}");
        }
        var oe = o.Equip;
        for (int i = 0; i < EquipPtrCount; i++)
        {
            string a = oe[i] == null ? "(none)" : itemName(oe[i]), b = Equip[i] == null ? "(none)" : itemName(Equip[i]);
            if (a != b) c.Add($"Equipment slot {i}: {a} -> {b}");
        }
        // Max HP, MP and stamina follow the stats (and some gear); listed only next to another change so an untouched file never shows one.
        if (c.Count > 0 && vitalsChanged)
        {
            if (vt.HpMax != o.loadedHpMax) c.Add($"Max HP: {o.loadedHpMax:N0} -> {vt.HpMax:N0}");
            if (vt.MpMax != o.loadedMpMax) c.Add($"Max MP: {o.loadedMpMax:N0} -> {vt.MpMax:N0}");
            if (vt.Stamina != o.loadedStaminaMax) c.Add($"Stamina: {o.loadedStaminaMax:N0} -> {vt.Stamina:N0}");
        }
        return c;
    }
}
