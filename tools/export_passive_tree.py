"""Writes Shared/passive-tree.json: how Path of Building numbers the passives, what the game calls them and how they are connected.

    python tools/export_passive_tree.py <clone of PathOfBuilding-PoE2>

Needed to turn a Path of Building link into a .build file: it names passives by number, the game by text, and it stores them
in no particular order. Run it after a patch changed the passive tree, then tools/sync_shared.py --push.
Game data (c) Grinding Gear Games.
"""
import json
import os
import re
import sys

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), '..'))
SMALL, NOTABLE, KEYSTONE, SOCKET, START = range(5)


def read(path):
    with open(path, encoding='utf-8', errors='replace') as file:
        return file.read()


def strings(block):
    return re.findall(r'"((?:[^"\\]|\\.)*)"', block)


def classes_of(text):
    """Name of the class -> its ascendancies, display name -> id of the game ("Lich" -> "Witch3")."""
    found, part = {}, text[text.index('\n\tclasses={'):]
    part = part[:part.index('\n\t},')]
    for block in re.findall(r'\n\t\t\[\d+\]=\{(.*?)\n\t\t\}', part, re.S):
        name = re.search(r'\n\t\t\tname="([^"]+)"', block)[1]
        found[name] = dict(zip(re.findall(r'\n\t{5}name="([^"]+)"', block), re.findall(r'\n\t{5}internalId="([^"]+)"', block)))
    return found


def acts_of(source):
    """From which level on how many passive points quests have given in total. Path of Building left the list out with 0.27: then the known one stays."""
    if not os.path.exists(f'{source}/src/Data/QuestRewards.lua'):
        return json.loads(read(f'{ROOT}/Shared/passive-tree.json'))['acts']
    acts = {1: [1, 0]}
    for quest in re.findall(r'\n\t\{(.*?)\n\t\}', read(f'{source}/src/Data/QuestRewards.lua'), re.S):
        points = re.search(r'\["questPoints"\] = (\d+)', quest)
        if not points:
            continue
        act = int(re.search(r'\["Act"\] = (\d+)', quest)[1]) + (3 if '"Cruel"' in quest else 0) + 1
        level = int(re.search(r'\["AreaLevel"\] = (\d+)', quest)[1])
        acts.setdefault(act, [0, 0])
        acts[act] = [max(acts[act][0], level), acts[act][1] + int(points[1])]
    total, result = 0, []
    for act in sorted(acts):
        total += acts[act][1]
        result.append([acts[act][0], total])
    return result


def main(source):
    version = re.findall(r'"([\d_]+)"', re.search(r'treeVersionList = \{([^}]*)\}', read(f'{source}/src/GameVersions.lua'))[1])[-1]
    text = read(f'{source}/src/TreeData/{version}/tree.lua')
    nodes, starts = {}, {}
    for number, node in re.findall(r'\n\t\t\[(\d+)\]=\{(.*?)\n\t\t\}', text[text.index('\n\tnodes={'):], re.S):
        name = re.search(r'\n\t\t\tstringId="((?:[^"\\]|\\.)*)"', node)
        start = re.search(r'\n\t\t\tclassesStart=\{(.*?)\n\t\t\t\}', node, re.S)
        if start:
            starts.update({x: int(number) for x in strings(start[1])})
        # Rewards of quests: they cannot be allocated and are not connected to anything
        if name and name[1].startswith('QuestFlag'):
            continue
        flag = lambda x: f'\n\t\t\t{x}=true' in node
        kind = START if start or flag('isAscendancyStart') else KEYSTONE if flag('isKeystone') else NOTABLE if flag('isNotable') else SOCKET if flag('isJewelSocket') else SMALL
        nodes[int(number)] = [name[1] if name else '', kind, [int(x) for x in re.findall(r'\n\t{5}id=(\d+)', node)]]
    if len(nodes) < 4000 or sum(' ' in n[0] for n in nodes.values()) > 50:
        sys.exit(f'tree {version} has no usable passive ids')
    data = {'tree': version, 'acts': acts_of(source), 'starts': starts, 'classes': classes_of(text), 'nodes': {str(n): nodes[n] for n in sorted(nodes)}}
    with open(f'{ROOT}/Shared/passive-tree.json', 'w', encoding='utf-8', newline='\n') as file:
        json.dump(data, file, separators=(',', ':'))
    print(f'tree {version}: {len(nodes)} passives, {len(starts)} class starts, acts {data["acts"]}')


if __name__ == '__main__':
    if len(sys.argv) != 2:
        sys.exit(__doc__)
    main(sys.argv[1])
