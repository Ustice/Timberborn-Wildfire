"""Audit two separate fire responses on the same shift, optionally across a restart."""
import csv
from math import floor
from pathlib import Path
import re
import sys

from check_backup_resume import compare, event, lines, original_trip
from check_bucket import KEY, entities
from worker_paths import check_route, identify_worker, require, samples, track


def fires(directory, restored):
    # Infer the alarms independently of the injected spark schedule.
    active = restored
    starts, burning, water = [], {}, []
    with (directory / 'trees.csv').open() as f:
        for row in csv.DictReader(f):
            t, tile = int(row['step']), int(row['tile'])
            hot = burning.setdefault(t, set())
            if float(row['rate']) > 0:
                hot.add(tile)
            if tile == 262 and float(row['water']) > 0:
                water.append((t, float(row['water'])))
    require(list(burning) == list(range(224 if restored else 4, 3201, 4)), 'Missing fire observation')
    for t, hot in burning.items():
        if hot and not active:
            starts.append((t, min(hot)))
        active = bool(hot)
    expected = [(44, 110), (1204, 262)]
    require(starts == expected[int(restored):], f'Unexpected fire episodes {starts}')
    return burning, water


def response(log, rows, burning, water):
    alarm, = event(log, 'alarm')
    start, = event(log, 'accepted')
    pickup, stock, free, after = event(log, 'pickup', r' stock=(\d+) free=(\d+) after=(\d+) slow=True')
    out = bool(lines(log, 'RUNNER recall '))
    if out:
        turn, = event(log, 'recall', ' reason=out')
        unload, before, restored = event(log, 'refund', r' stock=(\d+) after=(\d+)')
        require(pickup < turn < unload and restored == before+1 and not water and 'RUNNER poured ' not in log,
                'Missing physical return after burnout')
        require(turn==min(t for t,hot in burning.items() if t>=alarm and 262 not in hot),
                'Worker did not react on the first quiet tick')
    else:
        unload, = event(log, 'poured', r' at=\([^)]+\) tile=262 volume=0\.2')
        require(water and water[0][0]==unload+8 and abs(water[0][1]-.2)<.00001 and 262 in burning[unload],
                'Second bucket did not reach the new burning pine')
        require('RUNNER refund ' not in log, 'Spent water returned twice')
    home, = event(log, 'home')
    require(alarm == 1204 <= start <= pickup < unload < home, 'Wrong second response sequence')
    require(stock >= free > 120 and stock-1 == after, 'Second response violated the reserve')
    require(not re.search(r'^RUNNER (detached|released|reopened) ', log, re.M),
            'Unexpected interruption on second fire')
    require(len(lines(log, 'RUNNER offer ')) == 2, 'Both flags must be eligible again')
    actor = identify_worker(log, rows, start, pickup, unload, home)
    jobs = [r for r in rows if r['beaver'] == actor and start <= int(r['step']) <= home]
    post, = {r['post'] for r in jobs}
    require(post in ('16', '24') and all(r['logs']=='0' for r in jobs), 'Displaced existing cargo')
    path = track(rows, actor, 'water')
    check_route(log, path, pickup, unload, 'out' if out else None, target=262)
    for t, x, y, _ in path:
        if start <= t <= home and 0 <= x < 32 and 0 <= y < 16:
            require(floor(y)*32 + floor(x) not in burning[t], 'Fire contact on second trip')
    return dict(flag='North' if post=='24' else 'South', accepted=start, pickup=pickup,
                pour=None if out else unload, returned=unload if out else None,
                home=home, free=free)


def later(directory, stay, restored=False):
    log, rows = samples(directory)
    marker = 'GROVE restored watch=' if restored else 'GROVE watch stay='
    require(lines(log, marker)==[marker+str(stay)], 'Policy not preserved')
    require(lines(log, 'GROVE next incident ')==['GROVE next incident 1204'], 'Missing shift change')
    first, second = log.split('GROVE next incident 1204')
    require(lines(first, 'GROVE alert ')==([] if restored else ['GROVE alert 44 fire=1 tile=110']),
            'First alarm missing or duplicated')
    burning, water = fires(directory, restored)
    require(not any(KEY in c for c in entities(directory / 'aftermath.timber').values()), 'Outstanding trip')
    if not stay:
        require('RUNNER ' not in second and 'ROUTE ' not in second and not water and
                lines(second, 'GROVE declined ')==['GROVE declined 1204'], 'First fire limit ignored')
        return None
    require(lines(second,'GROVE alert ')==['GROVE alert 1204 fire=2 tile=262'] and
            'GROVE declined ' not in second, 'Missing new alert')
    return response(second, rows, burning, water)


def audit(control, replay=None):
    _, baseline, _, duty, _, _, _ = original_trip(control)
    require(duty['BackupAllowed'] is True and isinstance(duty['StayOnWatch'],bool), 'Missing standing order')
    require(max(baseline['delivered'].values()) < 1204, 'Timber job incomplete before second alarm')
    stay = duty['StayOnWatch']
    second = later(control, stay)
    print('First response',baseline,'Stay on watch',stay,'Second response',second)
    if replay:
        trial = compare(control, replay)
        require(max(trial['resumed']['delivered'].values()) < 1204, 'Logging interrupted on reload')
        resumed = later(replay, stay, True)
        print('Second response after restart',resumed)
        require(not stay or (second['pour'],second['returned'])==(resumed['pour'],resumed['returned']), 'Second unload timing changed')
    return baseline, second


if __name__ == '__main__':
    audit(*map(Path, sys.argv[1:]))
