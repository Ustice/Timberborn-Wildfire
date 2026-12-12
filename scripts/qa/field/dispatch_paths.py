"""Export local movement and observed tree outcomes from two audited Forest Watch runs."""
import csv
import json
import re
import sys
from pathlib import Path

from worker_paths import require, runner, samples


def trial(directory, recall):
    trip = runner(directory, recall=recall, require_plan=True)
    log = (directory / 'game.log').read_text()
    winds = [line for line in log.splitlines() if line.startswith('GROVE wind ')]
    require(len(winds) == 800, 'Missing weather')
    deaths = [[int(t), int(tile)] for t, tile in re.findall(r'^GROVE death (\d+) (\d+) \d+$', log, re.M)]
    require(len(set(tile for _, tile in deaths)) == len(deaths) and
            f' deaths={len(deaths)} alreadyDead=0' in log, 'Tree mortality mismatch')
    trip['path'] = [row[:3] for row in trip['path'] if row[0] >= trip['accepted']]
    trip['losses'] = deaths
    return trip, winds


def paired(dispatch, recall, control):
    pour, weather = trial(dispatch, False)
    back, other = trial(recall, True)
    require(weather == other, 'Different weather traces')
    held, _ = samples(control)
    require('WATCH selected allow=False' in held and 'RUNNER held 44' in held and
            'RUNNER pickup' not in held and 'RUNNER accepted' not in held, 'Invalid no-dispatch control')
    require(weather == [line for line in held.splitlines() if line.startswith('GROVE wind ')], 'Different control weather')
    require((control / 'trees.csv').read_bytes() == (recall / 'trees.csv').read_bytes(),
            'Recall altered tree observations relative to the no-dispatch control')
    with (dispatch / 'trees.csv').open() as one, (recall / 'trees.csv').open() as two:
        matched = 0
        readings = zip(csv.DictReader(one), csv.DictReader(two), strict=True)
        tiles = set()
        for step in range(4, 3201, 4):
            seen = set()
            for _ in range(140):
                a, b = next(readings)
                tile = int(a['tile'])
                require(int(a['step']) == step == int(b['step']) and tile == int(b['tile']) and
                        0 <= tile < 512 and tile not in seen, 'Tree order or identity differs')
                seen.add(tile)
                if step < pour['wet']:
                    require(a == b, 'Tree states diverged before contact')
                    matched += 1
            if step == 4:
                tiles = seen
            require(seen == tiles, 'Tree coverage changed')
        require(next(readings, None) is None, 'Extra tree observations')
    require(all(tile in tiles for trip in (pour, back) for _, tile in trip['losses']), 'Unknown tree lost')
    print(f'{matched} identical pre-contact observations across {len(tiles)} trees')
    return dict(pour=pour, back=back, trees=sorted(tiles))


if __name__ == '__main__':
    dispatch, recall, control, output = map(Path, sys.argv[1:])
    data = paired(dispatch, recall, control)
    output.write_text('const dispatchPaths=' + json.dumps(data, separators=(',', ':')) + '\n')
