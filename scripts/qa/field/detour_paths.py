"""Contrast two native walks after a retreat. Export only local coordinates and ticks."""
import csv
import json
import sys
from math import floor
from pathlib import Path

from dispatch_paths import trial
from worker_paths import require


def compare(front, detour):
    direct, weather = trial(front, 'front')
    around, other = trial(detour, 'detour')
    require(weather == other, 'Wind changed')
    tick = around['reroute']
    tile = around['blocked']
    require(direct['turn'] == around['turn'], 'Different retreat times')
    with (front / 'trees.csv').open() as one, (detour / 'trees.csv').open() as two:
        matched = 0
        tiles = set()
        for a, b in zip(csv.DictReader(one), csv.DictReader(two), strict=True):
            require((a['step'], a['tile']) == (b['step'], b['tile']), 'Missing tree reading')
            if int(a['step']) >= tick:
                break
            require(a == b, 'Trees changed before second ignition')
            tiles.add(int(a['tile']))
            matched += 1
    require(len(tiles) == 140 and matched == 140 * (tick // 4 - 1), 'Incomplete tree comparison')
    start = direct['pickup']
    require([p for p in direct['path'] if start <= p[0] <= tick] ==
            [p for p in around['path'] if start <= p[0] <= tick], 'Different approach')
    require(not any(i == tile and a <= tick <= b for i, a, b in direct['flames']), 'Control was already burning')
    require(any(i == tile and a == tick and b >= around['returned'] for i, a, b in around['flames']),
            'Expected an additional burning pine')
    def walk(trip):
        return [[x,y] for t,x,y in trip['path'] if trip['turn'] <= t <= trip['returned']]
    def visits(trip):
        return any((floor(x),floor(y)) == (tile % 32, tile // 32) for x,y in walk(trip))
    require(visits(direct) and not visits(around), 'Expected the worker to bypass a previously traversed tile')
    print(f'{matched} matching tree records before the second spark')
    return dict(direct=walk(direct), around=walk(around), tile=tile, via=around['via'],
                change=(tick-around['turn'])//4, reached=(around['reached']-around['turn'])//4,
                trees=sorted(tiles))


if __name__ == '__main__':
    front, detour, output = map(Path, sys.argv[1:])
    data = compare(front, detour)
    output.write_text('const walks=' + json.dumps(data, separators=(',', ':')) + '\n')
