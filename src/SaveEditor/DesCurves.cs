// Max HP, MP and stamina by stat level, as the game itself writes them into a save (base values, before equipment and form).
// HP (by Vitality) and MP (by Intelligence) are the game's own curves, rows 100 and 101 of its calccorrectgraph table (GameData). Stamina is not in
// the game's tables (the game program works it out itself); its numbers by Endurance (8-99) were measured from saves and the Japanese Seesaa Demon's
// Souls wiki. Every point checked against real saves from this game (HP 6, MP 5, stamina 5) is exact.
namespace SaveEditor;

public static class DesCurves
{
    const int StFrom = 8;
    static readonly int[] St = { 88, 90, 91, 93, 95, 97, 98, 100, 102, 104, 106, 108, 110, 112, 115, 117, 119, 121, 124, 126, 129, 131, 133, 136, 139, 141, 144, 146, 149, 152, 154, 157, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160 };

    // A stamina level below the table's first row (only possible with "Allow stats below the class minimum") uses that first row.
    public static int MaxHp(int vit) => GameData.Hp[Math.Clamp(vit, 1, 99) - 1];
    public static int MaxMp(int intelligence) => GameData.Mp[Math.Clamp(intelligence, 1, 99) - 1];
    public static int MaxStamina(int endurance) => St[Math.Clamp(endurance, StFrom, 99) - StFrom];
}
