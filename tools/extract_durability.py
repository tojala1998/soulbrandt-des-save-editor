"""Reads the maximum durability of every weapon and armor row out of the user's own Demon's Souls files
(param/gameparam/equipparamweapon.param and equipparamprotector.param, laid out by paramdef/*.paramdef)
and writes data/durability.json: {"weapon": {id: max}, "armor": {id: max}}. Numbers only, no names.
usage: python extract_durability.py "<path to PS3_GAME/USRDIR>" [durability.json]"""
import json, os, re, struct, sys

if len(sys.argv) < 2:
    sys.exit(__doc__)
G = sys.argv[1]
OUT = sys.argv[2] if len(sys.argv) > 2 else os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'data', 'durability.json')
SIZES = {'u8': 1, 's8': 1, 'u16': 2, 's16': 2, 'u32': 4, 's32': 4, 'f32': 4, 'dummy8': 1}


def field_offsets(name):
    """Byte offset of each field in a row, from the paramdef (fields are 0xAC bytes each from 0x30; the type string is 64 bytes in,
    the field's own name is the last word of the entry). Consecutive bit fields share one unit of their type."""
    t = open(os.path.join(G, 'paramdef', name + '.paramdef'), 'rb').read()
    cnt, sz = struct.unpack('>HH', t[8:12])
    out = {}; off = 0; unit = None
    for i in range(cnt):
        c = t[0x30 + i * sz: 0x30 + (i + 1) * sz]
        ts = c[64:72].split(bytes([0]))[0].decode('latin1').strip()
        m = re.fullmatch(r'(u8|s8|u16|s16|u32|s32|f32|dummy8)(\[(\d+)\])?(:(\d+))?', ts)
        if not m:
            sys.exit('unexpected field type %r in %s' % (ts, name))
        ty, arr, bits = m.group(1), m.group(3), m.group(5)
        nm = re.findall(rb'[A-Za-z_][A-Za-z0-9_]{2,}', c[100:])[-1].decode()
        size = SIZES[ty]
        if bits is not None:
            b = int(bits)
            if unit is None or unit[0] != ty or unit[1] + b > size * 8:
                if unit is not None:
                    off += SIZES[unit[0]]
                unit = [ty, 0, off]
            out[nm] = unit[2]; unit[1] += b
        else:
            if unit is not None:
                off += SIZES[unit[0]]; unit = None
            out[nm] = off; off += size * (int(arr) if arr else 1)
    return out


def table(param, paramdef):
    offs = field_offsets(paramdef)
    d = open(os.path.join(G, 'param', 'gameparam', param + '.param'), 'rb').read()
    n = struct.unpack('>H', d[0x0A:0x0C])[0]
    res = {}
    for i in range(n):
        id_, o, _ = struct.unpack('>III', d[0x30 + 12 * i: 0x3C + 12 * i])
        mx = struct.unpack('>H', d[o + offs['durabilityMax']: o + offs['durabilityMax'] + 2])[0]
        if mx:
            res[id_] = mx
    return res


out = {'weapon': table('equipparamweapon', 'equipparamweapon'), 'armor': table('equipparamprotector', 'equipparamprotector')}
json.dump(out, open(OUT, 'w'), separators=(',', ':'))
print('wrote', OUT, len(out['weapon']), 'weapons,', len(out['armor']), 'armor')
