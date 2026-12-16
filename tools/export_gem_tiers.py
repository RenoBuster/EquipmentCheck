"""Writes Shared/gem-tiers.json: which uncut gem level a gem needs, weaker versions of supports, traits of skills.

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


if __name__ == '__main__':
    if len(sys.argv) != 2:
        sys.exit(__doc__)
    t, n, tags = read(sys.argv[1].rstrip('/\\') + '/src/Data/Gems.lua')
    p = predecessors(t, n)
    target = os.path.join(os.path.dirname(__file__), '..', 'Shared', 'gem-tiers.json')
    with open(target, 'w', encoding='utf-8', newline='\n') as file:
        json.dump({'tiers': dict(sorted(t.items())), 'predecessors': dict(sorted(p.items())), 'traits': dict(sorted(tags.items()))}, file, ensure_ascii=False, indent=0)
    print(f'{len(t)} gems with a tier, {len(p)} predecessors, {len(tags)} skills with traits')
