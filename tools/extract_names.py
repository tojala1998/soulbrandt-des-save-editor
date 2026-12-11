"""Reads item names out of the user's own Demon's Souls disc files (msg/na_english/item.msgbnd)
and writes names.json. The names come from the user's disc; the output is for local use only."""
import json, struct, sys

if len(sys.argv) < 2:
    sys.exit("usage: python extract_names.py <path to PS3_GAME/USRDIR/msg/na_english/item.msgbnd> [names.json]")
SRC = sys.argv[1]
OUT = sys.argv[2] if len(sys.argv) > 2 else 'names.json'

d = open(SRC, 'rb').read()
assert d[:4] == b'BND3', 'not a BND3 file'
count = struct.unpack('>i', d[0x10:0x14])[0]
files = {}
for i in range(count):
    o = 0x20 + i * 0x18
    flags, size, off, fid, noff, usize = struct.unpack('>6i', d[o:o + 24])
    files[fid] = d[off:off + size]


def parse_fmg(f):
    magic, size, flag, groups, strings, table, _ = struct.unpack('>7I', f[:28])
    assert magic == 0x00010000, hex(magic)
    offs = struct.unpack('>%dI' % strings, f[table:table + 4 * strings])
    out = {}
    for g in range(groups):
        first_index, first_id, last_id = struct.unpack('>3I', f[0x1C + g * 12:0x1C + g * 12 + 12])
        for k in range(last_id - first_id + 1):
            so = offs[first_index + k]
            if so == 0:
                continue
            e = so
            while f[e:e + 2] != b'\0\0' or (e - so) % 2:
                e += 1
            name = f[so:e].decode('utf-16-be', 'replace').strip()
            if name:
                out[first_id + k] = name
    return out


# file ids in the bundle: 10 goods, 11 weapons, 12 armor, 13 accessories, 14 spells
names = {
    'goods': parse_fmg(files[10]),
    'weapons': parse_fmg(files[11]),
    'armor': parse_fmg(files[12]),
    'accessories': parse_fmg(files[13]),
    'spells': parse_fmg(files[14]),
}
json.dump({k: {str(i): n for i, n in sorted(v.items())} for k, v in names.items()},
          open(OUT, 'w', encoding='utf-8'), ensure_ascii=False, indent=0)
for k, v in names.items():
    print(k, len(v))
