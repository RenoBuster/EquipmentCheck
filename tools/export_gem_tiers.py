"""Writes Shared/gem-tiers.json: which uncut gem level a gem needs, weaker versions and names of supports, traits of skills,
and which skills an ascendancy passive grants.

    python tools/export_gem_tiers.py ../PathOfBuilding-PoE2

Run it after a game patch. Source is the gem data in Path of Building 2.
"""
import json
import os
import re
import sys


def read(path):
    with open(path, encoding='utf-8') as file:
        text = file.read()
    tiers, names, traits = {}, {}, {}
    for m in re.finditer(r'\n\t\["([^"]+)"\] = \{(.*?)\n\t\},', text, re.S):
        def value(key, m=m):
            x = re.search(r'\b' + key + r' = "?([^"\n]+?)"?,\n', m.group(2) + '\n')
            return x.group(1) if x else None
        key = (value('gameId') or m.group(1)).split('/')[-1].lower()
        if not key.startswith(('skillgem', 'supportgem')):
            continue
        names.setdefault(key, value('name') or '')
        tags = re.search(r'\ttags = \{(.*?)\}', m.group(2), re.S)
        if key.startswith('skillgem') and tags:
            traits[key] = sorted(set(re.findall(r'(\w+) = true', tags.group(1))) - {'grants_active_skill', 'strength', 'dexterity', 'intelligence'})
            # Hits with the shield or the fist: weapon damage does nothing for this skill
            if value('weaponRequirements') in ('Armoured Shield', 'Shield', 'Buckler', 'Unarmed'):
                traits[key].append('no_weapon')
        # Tier 0 means "not given" in the data (cannot be cut): then the plugin claims nothing
        if int(value('Tier') or 0) > 0:
            tiers[key] = min(int(value('Tier')), tiers.get(key, 99))
    return tiers, names, traits


def predecessors(tiers, names):
    # Only real pairs "X I" -> "X II". Other variants often have a different effect
    by_name = {n: k for k, n in names.items() if k.startswith('supportgem') and k in tiers}
    return {k: by_name[n[:-1]] for n, k in by_name.items() if n.endswith(' II') and n[:-1] in by_name and tiers[by_name[n[:-1]]] < tiers[k]}


def grants(source, gems):
    """Ascendancy passive -> the gems it grants. Some let the player choose, then there are several."""
    version = re.findall(r'"([\d_]+)"', re.search(r'treeVersionList = \{([^}]*)\}', open(f'{source}/src/GameVersions.lua', encoding='utf-8').read())[1])[-1]
    text = open(f'{source}/src/TreeData/{version}/tree.lua', encoding='utf-8', errors='replace').read()
    by_name = {}
    for m in re.finditer(r'\n\t\["([^"]+)"\] = \{(.*?)\n\t\},', gems, re.S):
        key = re.search(r'gameId = "([^"]+)"', m[2])[1].split('/')[-1].lower()
        for name in re.findall(r'\n\t\t(?:name|baseTypeName) = "([^"]+)"', m[2]):
            if key.startswith('skillgem'):
                by_name.setdefault(name, key)
    found = {}
    for node in re.findall(r'\n\t\t\[\d+\]=\{(.*?)\n\t\t\}', text[text.index('\n\tnodes={'):], re.S):
        passive = re.search(r'\n\t\t\tstringId="(Ascendancy[^"]*)"', node)
        keys = [by_name[n] for n in re.findall(r'Grants Skill: ([^"\n]+)', node) if n in by_name] if passive else []
        if keys:
            found[passive[1]] = sorted(set(keys))
    return found


if __name__ == '__main__':
    if len(sys.argv) != 2:
        sys.exit(__doc__)
    clone = sys.argv[1].rstrip('/\\')
    t, n, tags = read(clone + '/src/Data/Gems.lua')
    p = predecessors(t, n)
    g = grants(clone, open(clone + '/src/Data/Gems.lua', encoding='utf-8').read())
    target = os.path.join(os.path.dirname(__file__), '..', 'Shared', 'gem-tiers.json')
    with open(target, 'w', encoding='utf-8', newline='\n') as file:
        json.dump({'tiers': dict(sorted(t.items())), 'predecessors': dict(sorted(p.items())), 'traits': dict(sorted(tags.items())),
                   'supports': {k: v for k, v in sorted(n.items()) if k.startswith('supportgem') and v}, 'grants': dict(sorted(g.items()))}, file, ensure_ascii=False, indent=0)
    print(f'{len(t)} gems with a tier, {len(p)} predecessors, {len(tags)} skills with traits, {len(g)} passives that grant a skill')
