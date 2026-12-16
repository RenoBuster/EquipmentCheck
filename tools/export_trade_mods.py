"""Writes Trade/trade-mods.json: which mods exist per gear class, their tiers and their ids on the trade site.

    python tools/export_trade_mods.py ../PathOfBuilding-PoE2

Run it after a game patch. Source is the game data in Path of Building 2.

Format:
  stats    [[trade stat number, "+# to maximum Life"], ...]
  classes  {"Ring": {"k": "accessory.ring", "m": [[index into stats, "P"|"S", [[mod level, average roll], ...], 1 if only on special items], ...]}}
  bases    {"Helmet": [[level, name, armour, evasion, energy shield, damage min, damage max, attack time in ms], ...]}  best base per kind and level
  uniques  {"Goldrim": "Felt Cap"}
  runes    {"Greater Iron Rune": {"weapon": ["18% increased Physical Damage"], "armour": [...]}}  only what changes base values
"""
import glob
import json
import os
import re
import sys

# Class in the game -> category on the trade site (same mapping as TradeHelpers.getTradeCategory in Path of Building)
CATEGORY = {
    'Ring': 'accessory.ring', 'Amulet': 'accessory.amulet', 'Belt': 'accessory.belt', 'Helmet': 'armour.helmet', 'Gloves': 'armour.gloves',
    'Boots': 'armour.boots', 'Body Armour': 'armour.chest', 'Shield': 'armour.shield', 'Buckler': 'armour.buckler', 'Focus': 'armour.focus', 'Quiver': 'armour.quiver',
    'Wand': 'weapon.wand', 'Staff': 'weapon.staff', 'Warstaff': 'weapon.warstaff', 'Sceptre': 'weapon.sceptre', 'Bow': 'weapon.bow', 'Crossbow': 'weapon.crossbow',
    'Spear': 'weapon.spear', 'Flail': 'weapon.flail', 'Talisman': 'weapon.talisman', 'Dagger': 'weapon.dagger', 'Claw': 'weapon.claw',
    'One Hand Mace': 'weapon.onemace', 'One Hand Sword': 'weapon.onesword', 'One Hand Axe': 'weapon.oneaxe',
    'Two Hand Mace': 'weapon.twomace', 'Two Hand Sword': 'weapon.twosword', 'Two Hand Axe': 'weapon.twoaxe',
}


def read(path):
    with open(path, encoding='utf-8') as file:
        return file.read()


def base_tags(folder):
    """Every combination of tags that occurs among the base types of a class."""
    classes = {}
    for path in glob.glob(folder + '/Bases/*.lua'):
        for b in re.split(r'\nitemBases\[', read(path))[1:]:
            kind = re.search(r'\ttype = "([^"]+)"', b)
            tags = re.search(r'\ttags = \{([^}]*)\}', b)
            if not kind or not tags:
                continue
            t = frozenset(re.findall(r'(\w+) = true', tags.group(1)))
            k = kind.group(1)
            if k == 'Staff' and 'subType = "Warstaff"' in b:
                k = 'Warstaff'
            if k == 'Shield' and ('buckler' in t or 'subType = "Evasion"' in b and 'Buckler' in b[:400]):
                k = 'Buckler'
            # "Grasping Mail" (armour with ring mods) is a one-off and would distort the list
            if k not in ('Ring', 'Amulet', 'Belt') and t & {'ring', 'amulet', 'belt'}:
                continue
            if k in CATEGORY:
                classes.setdefault(k, set()).add(t)
    return classes


def base_values(folder):
    """Per class the best base types."""
    found = {}
    for path in glob.glob(folder + '/Bases/*.lua'):
        for b in re.split(r'\nitemBases\[', read(path))[1:]:
            def number(key, b=b):
                m = re.search(r'\b' + key + r' = ([\d.]+)', b)
                return float(m.group(1)) if m else 0
            kind, name = re.search(r'\ttype = "([^"]+)"', b), re.search(r'\tname = "([^"]+)"', b)
            if not kind or not name or 'not_for_sale = true' in b or 'demigods = true' in b or 'runeforged = true' in b:
                continue
            k = kind.group(1)
            k = 'Warstaff' if k == 'Staff' and 'subType = "Warstaff"' in b else 'Buckler' if k == 'Shield' and 'buckler = true' in b else k
            speed = number('AttackRateBase')
            values = [int(number('Armour')), int(number('Evasion')), int(number('EnergyShield')), int(number('PhysicalMin')), int(number('PhysicalMax')), round(1000 / speed) if speed else 0]
            if k not in CATEGORY or not any(values[:4]):
                continue
            family = tuple(w > 0 for w in values[:3]) if any(values[:3]) else 'weapon'
            found.setdefault(k, {}).setdefault(family, []).append([int(number('level')), name.group(1)] + values)
    result = {}
    for k, families in found.items():
        for family, bases in families.items():
            best = 0
            for e in sorted(bases, key=lambda e: e[0]):
                worth = (e[5] + e[6]) / 2 * 1000 / e[7] if family == 'weapon' and e[7] else sum(e[2:5])
                if worth > best:
                    best = worth
                    result.setdefault(k, []).append(e)
    return result


def runes(folder):
    """What runes change on the base values of weapons and armour. The trade site includes that in DPS, armour and so on."""
    base_value = re.compile(r'^(\d+% increased (Attack Speed|Physical Damage|Armour, Evasion and Energy Shield)|Adds \d+ to \d+ \w+ [Dd]amage|\+\d+ to (Armour|Evasion Rating|maximum Energy Shield))$')
    result = {}
    for name, block in re.findall(r'\n\t\["([^"]+)"\] = \{(.*?)\n\t\},', read(folder + '/ModRunes.lua'), re.S):
        for slot, content in re.findall(r'\n\t\t\["([a-z ]+)"\] = \{(.*?)\n\t\t\},', block, re.S):
            content = content.split('bonded = {')[0]
            lines = [z for z in re.findall(r'\n\t+"([^"]+)",', content) if base_value.match(z)]
            if 'localMod = true' in content and lines:
                result.setdefault(name, {})[slot] = lines
    return result


def average(text):
    """Average of a roll: "Adds (1-2) to (4-5) Damage" -> (1.5+4.5)/2, "+(5-8) to Strength" -> 6.5."""
    numbers = []
    for m in re.finditer(r'\((-?\d+(?:\.\d+)?)-(-?\d+(?:\.\d+)?)\)|(-?\d+(?:\.\d+)?)', text):
        numbers.append((float(m.group(1)) + float(m.group(2))) / 2 if m.group(1) else float(m.group(3)))
    if not numbers:
        return None
    return sum(numbers[:2]) / 2 if re.search(r'(\)|\d) to (\(|\d)', text) and len(numbers) > 1 else numbers[0]


def pattern(text):
    return re.sub(r'\(-?\d+(?:\.\d+)?--?\d+(?:\.\d+)?\)|\d+(?:\.\d+)?', '#', text)


def mods(folder):
    for line in read(folder + '/ModItem.lua').split('\n'):
        m = re.match(r'\t\["([^"]+)"\] = \{ type = "(\w+)"', line)
        hashes = re.search(r'tradeHashes = \{(.*)\} \},\s*$', line)
        if not m or m.group(2) not in ('Prefix', 'Suffix') or not hashes:
            continue
        keys = re.findall(r'"(\w+)"', re.search(r'weightKey = \{([^}]*)\}', line).group(1))
        weights = [int(x) for x in re.findall(r'\d+', re.search(r'weightVal = \{([^}]*)\}', line).group(1))]
        values = [(h, t.replace('\\n', '\n')) for h, t in re.findall(r'\[(\d+)\] = \{ "((?:[^"\\]|\\.)*)"', hashes.group(1))]
        yield m.group(2)[0], int(re.search(r'level = (\d+)', line).group(1)), list(zip(keys, weights)), values


def possible(weights, tags):
    for key, weight in weights:
        if key in tags:
            return weight > 0
    return False


def main(source):
    folder = source.rstrip('/\\') + '/src/Data'
    classes, every = base_tags(folder), list(mods(folder))
    stats, number, result = [], {}, {}
    for k in sorted(classes):
        single, hybrid, normal = {}, {}, set()
        # Mods from the Genesis tree only exist on special items: they can be bought, not found
        without_genesis = {frozenset(x for x in t if not x.startswith('genesis_tree')) for t in classes[k]}
        for kind, level, weights, values in every:
            if not any(possible(weights, t) for t in classes[k]):
                continue
            drops = any(possible(weights, t) for t in without_genesis)
            for h, text in values:
                if drops:
                    normal.add((h, pattern(text), kind))
                w = average(text)
                if w is None or w <= 0 or '\n' in text:
                    continue
                (single if len(values) == 1 else hybrid).setdefault((h, pattern(text), kind), {}).setdefault(level, []).append(w)
        entries = []
        for s, tiers in list(single.items()) + [(s, x) for s, x in hybrid.items() if not any(e[0] == s[0] for e in single)]:
            if s[:2] not in number:
                number[s[:2]] = len(stats)
                stats.append(list(s[:2]))
            # per level only the best roll, and only tiers that really improve on the previous ones
            short, best = [], 0
            for level in sorted(tiers):
                if max(tiers[level]) > best:
                    best = max(tiers[level])
                    short.append([level, round(best, 2)])
            entries.append([number[s[:2]], s[2], short] + ([] if s in normal else [1]))
        result[k] = {'k': CATEGORY[k], 'm': entries}
    uniques = {}
    for path in glob.glob(folder + '/Uniques/*.lua') + glob.glob(folder + '/Uniques/Special/*.lua'):
        for b in re.findall(r'\[\[\n(.*?)\]\]', read(path), re.S):
            z = b.split('\n')
            if len(z) > 1 and z[1] and ':' not in z[1] and '{' not in z[1]:
                uniques.setdefault(z[0].strip(), z[1].strip())
    target = os.path.join(os.path.dirname(__file__), '..', 'Trade', 'trade-mods.json')
    with open(target, 'w', encoding='utf-8', newline='\n') as file:
        json.dump({'stats': stats, 'classes': result, 'bases': base_values(folder), 'uniques': dict(sorted(uniques.items())), 'runes': runes(folder)}, file, ensure_ascii=False, separators=(',', ':'))
    print(f'{len(stats)} stats, {len(result)} classes, {len(uniques)} uniques')
    missing = set(CATEGORY) - set(result)
    if missing:
        print('no data for:', missing)


if __name__ == '__main__':
    if len(sys.argv) != 2:
        sys.exit(__doc__)
    main(sys.argv[1])
