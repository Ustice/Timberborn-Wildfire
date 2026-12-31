"""Rebuild player artwork in isolation and compare it with the mod's data folder."""
from pathlib import Path
import shutil
import subprocess
import sys
from tempfile import TemporaryDirectory


ROOT = Path(__file__).resolve().parents[2]
DATA = Path('src/Wildfire.Timberborn/Data')
ART = Path('art/fire-response')
TOOLS = Path('scripts/art')
GOODS = Path('docs/reference/assets/goods-icons')
STATUS_EXPORT = '7b29c1271d147529e376a7bf1feb48927b2c561d'
ASH_EXPORT = 'b63dd9bb22ea7dcaab153da5e00dfa7f8c3f1eb0'


def run_export(tree, *args):
    try:
        subprocess.check_output(args, cwd=tree, stderr=subprocess.STDOUT)
    except subprocess.CalledProcessError as failure:
        sys.stderr.buffer.write(failure.output)
        raise SystemExit(f'Export failed: {args[-1]}') from None


def build_models(tree):
    buildings = DATA / 'Buildings/FireResponse'
    (tree / DATA / 'Equipment/FireResponse').mkdir(parents=True)
    # Stage inputs only. A missing output must never pass by copying a shipped mesh.
    for pattern in (TOOLS / '*.py', buildings / '*.blueprint.json', ART / 'FireBell_Folktails.glb',
                    ART / 'WardenStation_Ironteeth.glb', ART / 'WardenSprayer.glb'):
        for source in ROOT.glob(str(pattern)):
            target = tree / source.relative_to(ROOT)
            target.parent.mkdir(parents=True, exist_ok=True)
            shutil.copyfile(source, target)

    run_export(tree, sys.executable, TOOLS / 'split_warden_sprayer.py')
    for part in (tree / ART / 'attachments').iterdir():
        if part.read_bytes() != (ROOT / ART / 'attachments' / part.name).read_bytes():
            raise SystemExit(f'Sprayer source differs: {part.name}')
    for name in ('response_buildings', 'sensors', 'mist_tower', 'smoke_fan', 'bucket', 'warden_attachments'):
        run_export(tree, 'blender', '--background', '--factory-startup', '--python-exit-code', '1',
                   '--python', TOOLS / f'export_{name}.py')


def build_sprites(tree):
    sprites = tree / DATA / 'Sprites'
    for folder in ('FireResponse', 'Goods', 'StatusIcons'):
        (sprites / folder).mkdir(parents=True)

    def render(source, destination):
        subprocess.run(['rsvg-convert', ROOT / source, '-o', sprites / destination], check=True)

    for svg in (ROOT / ART / 'icons').glob('*.svg'):
        render(svg, f'FireResponse/{svg.stem}.png')
    for svg in (ROOT / GOODS).glob('Wildfire*.svg'):
        render(svg, f'Goods/{svg.stem}.png')
    render(TOOLS / 'choking.svg', 'StatusIcons/WildfireChokingStatus.png')
    render(TOOLS / 'structure_damage.svg', 'StatusIcons/WildfireStructureDamageStatus.png')

    # The layered originals have no command-line renderer. Compare their first exports.
    def original(blob, destination):
        data = subprocess.check_output(['git', 'cat-file', 'blob', blob], cwd=ROOT)
        (sprites / destination).write_bytes(data)

    for status in ('Burned', 'Burning', 'Coughing'):
        original(f'{STATUS_EXPORT}:status-{status.lower()}.png',
                 f'StatusIcons/Wildfire{status}Status.png')
    for ash in ('FertileAshIcon.png', 'ContaminatedAshIcon.png'):
        original(f'{ASH_EXPORT}:{GOODS.as_posix()}/{ash}', f'Goods/{ash}')


def compare(tree, extension):
    def files(root):
        return {p.relative_to(root) for p in root.rglob('*' + extension)}

    source, rebuilt = ROOT / DATA, tree / DATA
    expected, actual = files(source), files(rebuilt)
    if not expected:
        raise SystemExit(f'No {extension} files found in {source}')
    if expected != actual:
        for path in sorted(expected - actual):
            print(f'Only in mod: {path}', file=sys.stderr)
        for path in sorted(actual - expected):
            print(f'Only rebuilt: {path}', file=sys.stderr)
        raise SystemExit(f'Unexpected {extension} inventory')
    for path in sorted(expected):
        if (source / path).read_bytes() != (rebuilt / path).read_bytes():
            raise SystemExit(f'Artwork differs: {path}')
    print(f'Matched {len(expected)} {extension} files')


if __name__ == '__main__':
    with TemporaryDirectory() as folder:
        work = Path(folder)
        build_sprites(work)
        compare(work, '.png')
        build_models(work)
        compare(work, '.timbermesh')
