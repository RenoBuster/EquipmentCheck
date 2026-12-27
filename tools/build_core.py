"""Builds the calculation core in pob/ from a clone of Path of Building 2.

    git clone --depth 1 https://github.com/PathOfBuildingCommunity/PathOfBuilding-PoE2 ../PathOfBuilding-PoE2
    python tools/build_core.py ../PathOfBuilding-PoE2

Run it after a game patch, once Path of Building has the new data. Close ExileCore2 first.

What goes in:
  * src/, runtime/lua and the few libraries the calculation needs, from the clone. Nothing there is changed.
  * core/engine/ from this repository: the JSON interface (api/plugin.lua) and the minion army model.
  * core/host/ from this repository, compiled with "dotnet publish": starts LuaJIT without the Path of Building window.
    Only with --host, after its source has changed. Otherwise the programs that are there stay: every build gives other
    bytes, and players of old versions cannot update a program that is running.
What stays out: graphics, old passive trees, export scripts and everything for the user interface.

Needs Python 3.10+ and the .NET 10 SDK. No other packages.
"""
import os
import re
import shutil
import subprocess
import sys
import tempfile

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), '..'))
IMAGES = ('png', 'webp', 'jpg', 'dds', 'zst')
LIBRARIES = ('lua51.dll', 'lua-utf8.dll', 'msvcr100.dll', 'zlib1.dll', 'lzip.dll')


def needed(path, tree):
    name = path.rsplit('/', 1)[-1]
    ending = name.rsplit('.', 1)[-1].lower()
    if path.startswith('src/TreeData/'):
        # The calculation reads tree.lua. tree.json holds the same again
        return path.split('/')[2] in (tree, 'legion') and ending in ('lua', 'json', 'txt') and name != 'tree.json'
    if path.startswith(('src/Assets/', 'src/Export/')):
        return False
    if path.startswith('runtime/lua/'):
        return True
    if path.startswith('runtime/'):
        return name in LIBRARIES
    return ending not in IMAGES


def newest_tree(source):
    versions = re.search(r'treeVersionList = \{([^}]*)\}', read(f'{source}/src/GameVersions.lua')).group(1)
    return re.findall(r'"([^"]+)"', versions)[-1]


def read(path):
    with open(path, encoding='utf-8') as file:
        return file.read()


def update_passive_ids(source, tree):
    """The game names passives by text ("lightning14"), the tree by number. Newer trees carry both."""
    text = read(f'{source}/src/TreeData/{tree}/tree.lua')
    text = text[text.index('\n\tnodes={'):]
    found = {}
    for number, node in re.findall(r'\n\t\t\[(\d+)\]=\{(.*?)\n\t\t\}', text, re.S):
        name = re.search(r'\n\t\t\tstringId="((?:[^"\\]|\\.)*)"', node)
        if name:
            found[int(number)] = name[1]
    # Path of Building once shipped display names in this field. Ids never contain spaces
    if len(found) < 4000 or sum(' ' in x for x in found.values()) > 50:
        print(f'  tree {tree} has no usable passive ids, keeping core/engine/passive_ids.lua')
        return
    with open(f'{ROOT}/core/engine/passive_ids.lua', 'w', encoding='utf-8', newline='\n') as file:
        file.write(f'-- Made by tools/build_core.py from the passive tree {tree}. Game data (c) Grinding Gear Games.\nreturn {{\n\t["{tree}"] = {{\n')
        file.writelines(f'\t\t[{n}] = "{found[n]}",\n' for n in sorted(found))
        file.write('\t},\n}\n')
    print(f'  {len(found)} passive ids')


def main(source, new_host):
    source = os.path.abspath(source)
    if not os.path.exists(f'{source}/src/HeadlessWrapper.lua'):
        sys.exit(f'{source} is not a clone of PathOfBuilding-PoE2')
    tree, target = newest_tree(source), f'{ROOT}/pob'
    print(f'passive tree {tree}')
    update_passive_ids(source, tree)

    fresh = target + '.new'
    shutil.rmtree(fresh, ignore_errors=True)
    count = size = 0
    for folder in ('src', 'runtime'):
        for where, _, files in os.walk(f'{source}/{folder}'):
            for name in files:
                path = os.path.relpath(os.path.join(where, name), source).replace('\\', '/')
                if needed(path, tree):
                    os.makedirs(os.path.dirname(f'{fresh}/{path}'), exist_ok=True)
                    shutil.copy(f'{source}/{path}', f'{fresh}/{path}')
                    count, size = count + 1, size + os.path.getsize(f'{fresh}/{path}')
    for name in ('manifest.xml', 'LICENSE.md'):
        shutil.copy(f'{source}/{name}', f'{fresh}/{name}')
    shutil.copytree(f'{ROOT}/core/engine', f'{fresh}/web/engine')

    if not new_host and os.path.exists(f'{target}/host/luahost.exe'):
        shutil.copytree(f'{target}/host', f'{fresh}/host')
    else:
        build_host(fresh)

    shutil.rmtree(target, ignore_errors=True)
    os.replace(fresh, target)
    print(f'{count} files, {size / 1e6:.0f} MB -> pob/. Now run: dotnet run --project tests')


def build_host(fresh):
    with tempfile.TemporaryDirectory() as temp:
        result = subprocess.run(['dotnet', 'publish', f'{ROOT}/core/host/luahost.csproj', '-c', 'Release', '-o', f'{temp}/out', '--nologo', '-v', 'q',
                                 f'-p:BaseIntermediateOutputPath={temp}/obj/', f'-p:OutputPath={temp}/bin/'])
        if result.returncode != 0:
            sys.exit('the host did not compile')
        os.makedirs(f'{fresh}/host')
        for name in ('luahost.exe', 'luahost.dll', 'luahost.runtimeconfig.json', 'luahost.deps.json'):
            shutil.copy(f'{temp}/out/{name}', f'{fresh}/host/{name}')


if __name__ == '__main__':
    folders = [a for a in sys.argv[1:] if a != '--host']
    if len(folders) != 1:
        sys.exit(__doc__)
    main(folders[0], '--host' in sys.argv)
