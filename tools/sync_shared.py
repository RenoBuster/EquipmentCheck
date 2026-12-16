"""The folder Shared/ is the same in EquipmentCheck and BuildGuide. This compares or copies it.

    python tools/sync_shared.py ../BuildGuide          shows differences
    python tools/sync_shared.py ../BuildGuide --push   copies Shared/ from here to there

ExileCore2 clones every plugin on its own, so each repository has to be complete. That is why the folder exists twice
instead of being a submodule.
"""
import filecmp
import os
import shutil
import sys

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), '..'))


def files(folder):
    return {os.path.relpath(os.path.join(where, name), folder).replace('\\', '/') for where, _, names in os.walk(folder) for name in names}


def main(other, push):
    here, there = f'{ROOT}/Shared', f'{os.path.abspath(other)}/Shared'
    if not os.path.isdir(there):
        sys.exit(f'{there} not found')
    a, b = files(here), files(there)
    different = sorted(a ^ b) + sorted(f for f in a & b if not filecmp.cmp(f'{here}/{f}', f'{there}/{f}', shallow=False))
    if not different:
        print('Shared/ is identical')
        return 0
    print('different:', ', '.join(different))
    if not push:
        return 1
    shutil.rmtree(there)
    shutil.copytree(here, there)
    print('copied. Run the tests in both repositories')
    return 0


if __name__ == '__main__':
    if len(sys.argv) < 2:
        sys.exit(__doc__)
    sys.exit(main(sys.argv[1], '--push' in sys.argv[2:]))
