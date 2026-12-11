// Max HP, MP and stamina by stat level, as the game itself writes them into a save (base values, before equipment and form).
// HP (Vitality 8-99) is the table of the Mugen Monkey Demon's Souls planner; MP (Intelligence 7-99) and stamina (Endurance 8-99)
// come from the Japanese Seesaa Demon's Souls wiki. Every point checked against real saves from this game (HP 6, MP 5, stamina 5) is exact.
namespace SaveEditor;

public static class DesCurves
{
    const int HpFrom = 8, MpFrom = 7, StFrom = 8;
    static readonly int[] Hp = { 531, 552, 573, 594, 616, 638, 659, 682, 698, 719, 742, 767, 793, 821, 849, 878, 908, 938, 970, 1001, 1034, 1066, 1100, 1123, 1147, 1170, 1193, 1216, 1239, 1261, 1283, 1304, 1325, 1346, 1366, 1386, 1405, 1424, 1442, 1458, 1474, 1489, 1500, 1508, 1517, 1526, 1535, 1544, 1553, 1562, 1571, 1580, 1588, 1597, 1606, 1615, 1623, 1632, 1641, 1649, 1658, 1666, 1675, 1683, 1692, 1700, 1709, 1717, 1725, 1734, 1742, 1750, 1758, 1767, 1775, 1783, 1791, 1799, 1807, 1814, 1822, 1830, 1837, 1845, 1852, 1860, 1867, 1874, 1881, 1888, 1894, 1900 };
    static readonly int[] Mp = { 41, 49, 57, 65, 73, 81, 89, 97, 106, 109, 114, 119, 125, 131, 137, 143, 150, 157, 163, 170, 178, 185, 192, 200, 207, 215, 223, 231, 239, 247, 255, 263, 271, 280, 284, 289, 294, 298, 303, 307, 312, 316, 320, 325, 329, 333, 337, 341, 344, 348, 351, 354, 357, 360, 362, 365, 367, 370, 372, 375, 377, 380, 382, 385, 387, 389, 392, 394, 397, 399, 402, 404, 406, 409, 411, 413, 416, 418, 420, 423, 425, 427, 429, 432, 434, 436, 438, 440, 442, 444, 446, 448, 450 };
    static readonly int[] St = { 88, 90, 91, 93, 95, 97, 98, 100, 102, 104, 106, 108, 110, 112, 115, 117, 119, 121, 124, 126, 129, 131, 133, 136, 139, 141, 144, 146, 149, 152, 154, 157, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160, 160 };

    // A level below the table's first row (only possible with "Allow stats below the class minimum") uses that first row.
    public static int MaxHp(int vit) => Hp[Math.Clamp(vit, HpFrom, 99) - HpFrom];
    public static int MaxMp(int intelligence) => Mp[Math.Clamp(intelligence, MpFrom, 99) - MpFrom];
    public static int MaxStamina(int endurance) => St[Math.Clamp(endurance, StFrom, 99) - StFrom];
}
