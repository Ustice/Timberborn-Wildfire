"""Audit a two-flag shift with three fires, optionally across a restart."""
import csv
from math import floor
from pathlib import Path
import re

from check_backup_resume import compare_trip, event, lines, original_trip
from check_bucket import KEY, after, entities
from worker_paths import check_route, identify_worker, require, samples, track


# Only the audit and stimulus know the expected times and locations.
EPISODES = [(44, 110), (1204, 262), (1604, 270)]


def fires(directory, restored):
    # Infer the alarms independently of the injected spark schedule.
    active = restored
    starts, burning, water = [], {}, {tile: [] for _, tile in EPISODES[1:]}
    with (directory / 'trees.csv').open() as f:
        for row in csv.DictReader(f):
            t, tile = int(row['step']), int(row['tile'])
            hot = burning.setdefault(t, set())
            if float(row['rate']) > 0:
                hot.add(tile)
            if tile in water and float(row['water']) > 0:
                water[tile].append((t, float(row['water'])))
    require(list(burning) == list(range(224 if restored else 4, 3201, 4)), 'Missing fire observation')
    for t, hot in burning.items():
        if hot and not active:
            starts.append((t, min(hot)))
        active = bool(hot)
    require(starts == EPISODES[int(restored):], f'Unexpected fire episodes {starts}')
    return burning, water


def response(log, rows, burning, water, episode):
    when, target = episode
    alarm, = event(log, 'alarm')
    start, = event(log, 'accepted')
    pickup, stock, free, after = event(log, 'pickup', r' stock=(\d+) free=(\d+) after=(\d+) slow=True')
    out = bool(lines(log, 'RUNNER recall '))
    if out:
        turn, = event(log, 'recall', ' reason=out')
        unload, before, restored = event(log, 'refund', r' stock=(\d+) after=(\d+)')
        require(pickup < turn < unload and restored == before+1 and not water and 'RUNNER poured ' not in log,
                'Missing physical return after burnout')
        require(turn==min(t for t,hot in burning.items() if t>=alarm and target not in hot),
                'Worker did not react on the first quiet tick')
    else:
        unload, = event(log, 'poured', rf' at=\([^)]+\) tile={target} volume=0\.2')
        require(water and water[0][0]==unload+8 and abs(water[0][1]-.2)<.00001 and target in burning[unload],
                'Bucket did not reach the new burning pine')
        require('RUNNER refund ' not in log, 'Spent water returned twice')
    home, = event(log, 'home')
    require(alarm == when <= start <= pickup < unload < home, 'Wrong response sequence')
    require(stock >= free > 120 and stock-1 == after, 'Response violated the reserve')
    require(not re.search(r'^RUNNER (detached|released|reopened) ', log, re.M),
            'Unexpected interruption during later alarm')
    require(len(lines(log, 'RUNNER offer ')) == 2, 'Both flags must be eligible again')
    actor = identify_worker(log, rows, start, pickup, unload, home)
    jobs = [r for r in rows if r['beaver'] == actor and start <= int(r['step']) <= home]
    post, = {r['post'] for r in jobs}
    require(post in ('16', '24') and all(r['logs']=='0' for r in jobs), 'Displaced existing cargo')
    path = track(rows, actor, 'water')
    check_route(log, path, pickup, unload, 'out' if out else None, target=target)
    for t, x, y, _ in path:
        if start <= t <= home and 0 <= x < 32 and 0 <= y < 16:
            require(floor(y)*32 + floor(x) not in burning[t], 'Fire contact on the trip')
    return dict(flag='North' if post=='24' else 'South', accepted=start, pickup=pickup,
                pour=None if out else unload, returned=unload if out else None,
                home=home, free=free)


def later(directory, stay, restored=False):
    log, rows = samples(directory)
    marker = 'GROVE restored watch=' if restored else 'GROVE watch stay='
    require(lines(log, marker)==[marker+str(stay)], 'Policy not preserved')
    first, *following = log.split('GROVE next incident ')
    require(lines(first, 'GROVE alert ')==([] if restored else ['GROVE alert 44 fire=1 tile=110']),
            'First alarm missing or duplicated')
    burning, water = fires(directory, restored)
    require(not any(KEY in c for c in entities(directory / 'aftermath.timber').values()), 'Outstanding trip')
    require(len(following)==len(EPISODES)-1, 'Missing or duplicate alarm')
    results = []
    for number, (episode, part) in enumerate(zip(EPISODES[1:], following), 2):
        t, tile = episode
        require(part.startswith(str(t)+'\n'), 'Alert did not follow the first flame')
        if not stay:
            require('RUNNER ' not in part and 'ROUTE ' not in part and not water[tile] and
                    lines(part, 'GROVE declined ')==[f'GROVE declined {t}'], 'First fire limit ignored')
            continue
        require(lines(part,'GROVE alert ')==[f'GROVE alert {t} fire={number} tile={tile}'] and
                'GROVE declined ' not in part, 'Missing new alert')
        results.append(response(part, rows, burning, water[tile], episode))
    return results


def consistency(control, replay, trips, resumed, strict):
    # A new native assignment may change the next physical input. Until
    # water actually arrives, even a one-bit solver divergence is a failure.
    require(len(trips)==len(resumed), 'Number of responses changed')
    contact = 3204
    for a,b in zip(trips, resumed):
        require((a['pour'] is None)==(b['pour'] is None), 'Withdrawal outcome changed')
        if a['pour'] != b['pour']:
            contact = min(contact, a['pour']+8, b['pour']+8)
    evidence = {}
    for name, start, count, scale in [('trees.csv',220,104300,1), ('deposits.csv',55,7680,4)]:
        a, b = (after(folder,name,offset) for folder,offset in [(control,start),(replay,0)])
        require(len(a)==len(b)==count, 'Missing observations in '+name)
        matched, different = 0, 0
        for left,right in zip(a,b):
            index = 2 if scale==1 else 3
            require(left.split(',',index)[:index]==right.split(',',index)[:index], 'Observation moved')
            if int(left.split(',',1)[0])*scale < contact:
                require(left==right, name+' diverged before a changed water input')
                matched+=1
            elif left!=right:
                different+=1
        evidence[name] = dict(matched=matched, different=different)
    print('First changed water contact',contact if contact<=3200 else None,evidence)
    if strict:
        require(contact>3200, 'A later dispatch changed the time of water contact')
    return evidence


def audit(control, replay=None, strict=False):
    _, baseline, _, duty, _, _, _ = original_trip(control)
    require(duty['BackupAllowed'] is True and isinstance(duty['StayOnWatch'],bool), 'Missing standing order')
    require(max(baseline['delivered'].values()) < 1204, 'Timber job incomplete before second alarm')
    stay = duty['StayOnWatch']
    trips = later(control, stay)
    print('First response',baseline,'Stay on watch',stay,'Later responses',trips)
    restart = None
    if replay:
        trial = compare_trip(control, replay)
        require(max(trial['resumed']['delivered'].values()) < 1204, 'Logging interrupted on reload')
        resumed = later(replay, stay, True)
        print('Later responses after restart',resumed)
        evidence = consistency(control, replay, trips, resumed, strict)
        restart = dict(later=resumed, trees=evidence['trees.csv'], ash=evidence['deposits.csv'])
    return baseline, trips, restart


if __name__ == '__main__':
    import argparse
    cli = argparse.ArgumentParser(description=__doc__)
    cli.add_argument('control', type=Path)
    cli.add_argument('replay', type=Path, nargs='?')
    cli.add_argument('--strict', action='store_true', help='Require the same later pour times as well')
    audit(**vars(cli.parse_args()))
