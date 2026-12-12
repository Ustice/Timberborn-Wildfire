"""Verify an interrupted return and its settlement policy across a native restart."""
import csv
from math import dist
from pathlib import Path
import re

from check_backup import backup, deposits, first_response, stood_down
from check_bucket import STEP, KEY, after, checkpoint, entities
from check_interruption import dismissal
from worker_paths import check_route, identify_worker, require, samples, track


def lines(text, key):
    return [line for line in text.splitlines() if line.startswith(key)]


def event(log, label, pattern=''):
    line, = lines(log, 'RUNNER ' + label + ' ')
    m = re.fullmatch(r'RUNNER ' + label + r' (\d+)' + pattern, line)
    require(m, f'Malformed {label}')
    return tuple(map(int, m.groups()))


def original_trip(folder):
    log, rows = samples(folder)
    policy, = lines(log, 'WATCH ')
    require(policy in ('WATCH backup allow=True', 'WATCH backup allow=False'), 'Unknown policy')
    send = policy.endswith('=True')
    control = backup(folder) if send else stood_down(folder)
    first = log.split('RUNNER reopened ')[0]
    accepted, = event(first, 'accepted')
    pickup, *_ = event(first, 'pickup', r' stock=(\d+) free=(\d+) after=(\d+) slow=True')
    refund, = event(first, 'released')
    actor = identify_worker(first, rows, accepted, pickup, refund, refund)
    path = track(rows, actor, 'water')
    identity, duty = checkpoint(folder, dict(pickup=pickup, path=path), returning=True)
    require(duty['BackupAllowed'] is send, 'Saved policy differs from the panel')
    saved = entities(folder / 'bucket.timber')
    post = str(saved[duty['Flag']]['BlockObject']['Coordinates']['Y'])
    previous, = [r['post'] for r in rows if r['beaver']==actor and int(r['step'])==STEP-4]
    require(post == previous and post in ('16','24'), 'Checkpoint saved the wrong donor')
    return log, control, identity, duty, post, path, refund


def replacement(folder, log, rows, first, post, returned, mark, resumed):
    retry, = event(log, 'reopened')
    start, = event(log, 'accepted')
    pickup, stock, free, left = event(log, 'pickup', r' stock=(\d+) free=(\d+) after=(\d+) slow=True')
    pour, = event(log, 'poured', r' at=\([^)]+\) tile=110 volume=0\.2')
    home, = event(log, 'home')
    require(returned < retry <= start <= pickup < pour < home < mark < resumed, 'Overlapping jobs')
    require(stock >= free > 120 and left == stock-1, 'Unauthorized second withdrawal')
    second = log.split('RUNNER reopened ')[1]
    actor = identify_worker(second, rows, start, pickup, pour, home)
    other = '24' if post=='16' else '16'
    jobs = [r for r in rows if r['beaver']==actor and start <= int(r['step']) <= home]
    require(first != actor and {r['post'] for r in jobs} == {other}, 'Backup came from the wrong flag')
    check_route(second, track(rows, actor, 'water'), pickup, pour, None)
    with (folder / 'trees.csv').open() as f:
        trees = {int(r['step']): r for r in csv.DictReader(f) if r['tile']=='110'}
    wet = min(t for t,r in trees.items() if float(r['water']) > 0)
    require(wet == pour+8 and abs(float(trees[wet]['water'])-.2)<.00001 and float(trees[pour]['rate'])>0,
            'Missing water contact on the burning pine')
    return dict(retry=retry, second=start, refill=pickup, pour=pour, wet=wet, home=home,
                delivered=deposits(rows, mark, other, actor, resumed))


def motion(original, replay, returned, strict):
    def positions(text):
        return {int(t): tuple(map(float,(x,y,z)))
                for line in lines(text, 'RUNNER position ')
                for t,x,y,z,_ in [line.split()[2:]] if STEP < int(t) <= returned}
    reference, observed = positions(original), positions(replay)
    require(list(reference)==list(observed)==list(range(STEP+4,returned+1,4)), 'Missing return samples')
    errors = []
    previous = None
    for step, point in reference.items():
        delta = dist(point, observed[step])
        # Use the same bound as the outbound checkpoint test. Report
        # smaller deviations even if timing and mortality are unchanged.
        limit = 0 if previous is None else dist(point,previous)
        require(delta <= limit + .00002, 'Restart moved the worker more than a native stride')
        previous = point
        errors.append(delta)
    print('Return observations',len(errors),'max drift',max(errors))
    if strict:
        require(max(errors)<.01,'Return walk diverged from control by at least .01 tiles')
    return max(errors)


def compare_trip(control, replay, strict=False):
    original, baseline, identity, duty, post, path, refund = original_trip(control)
    full, rows = samples(replay)
    log = first_response(replay, full)
    send = duty['BackupAllowed']
    require(lines(log, 'WATCH ') == ['WATCH resumed 220'], 'Policy was selected again instead of restored')
    require(lines(log, 'RUNNER policy ') == [f'RUNNER policy backup={send}'], 'Wrong restored policy')
    require(lines(log, 'RUNNER restored ') == [
        f"RUNNER restored {STEP} pickup={duty['Pickup']} tile={duty['Stand']} slow=True"], 'Wrong worker state')
    require(not re.search(r'^RUNNER (alarm|recall|detached|saved) ', log, re.M), 'Duplicate alarm or pause')
    returned, before, stock = event(log, 'refund', r' stock=(\d+) after=(\d+)')
    require(returned == refund and stock==before+1 and event(log,'released')==(returned,), 'Lost return')
    first = log.split('RUNNER reopened ')[0]
    require(not re.search(r'^RUNNER (pickup|accepted|poured|home|walk) ', first, re.M), 'Restart replayed work')
    actor = identify_worker(first, rows, STEP, STEP, returned, returned)
    dismissal(log, rows, actor, STEP, returned, post, restored=True)
    observed = track(rows, actor, 'water')
    require([r[0] for r in observed]==list(range(STEP+4,3201,4)), 'Incomplete worker observations')
    expected = {t:(x,y) for t,x,y,_ in path}
    require(dist(observed[0][1:3],expected[STEP+4]) < .001, 'Checkpoint moved')
    require(dist(next(p[1:3] for p in observed if p[0]==returned),(-.5,17.5))<.25, 'Remote refund')
    drift = motion(original,log,returned,strict)
    mark, = event(log, 'mark')
    resumed, = event(log, 'resumed', ' logs=2')
    require(340 <= mark < resumed, 'Missing flag reopening')
    if send:
        result = replacement(replay, log, rows, actor, post, returned, mark, resumed)
    else:
        require('RUNNER reopened ' not in log, 'Stand-down ignored')
        result = dict(delivered=deposits(rows, mark))
    final = entities(replay / 'aftermath.timber')
    require(identity in final and not any(KEY in c for c in final.values()), 'Missing worker or open alarm')
    require(lines(full,'GROVE wind ') == lines(original,'GROVE wind ')[STEP//4:], 'Weather diverged')
    require(lines(full,'GROVE death ') == lines(original,'GROVE death '), 'Mortality diverged')
    if send:
        for key in ('retry','second','refill','pour','wet','home'):
            require(result[key] == baseline[key], f'Backup timing diverged at {key}')
    print('Control',baseline,'Resumed',result,'return',returned,'maximum return drift',drift)
    return dict(enabled=send, post=post, refund=returned, drift=drift,
                control=baseline, resumed=result)


def compare(control, replay, strict=False):
    trial = compare_trip(control, replay, strict)
    for name, start, count in [('trees.csv', STEP, 104300), ('deposits.csv', STEP//4, 7680)]:
        data=after(replay,name,0)
        require(len(data)==count and data==after(control,name,start),f'{name} diverged')
    print('Verified saved policy, physical return, both timber deliveries and identical fire and ash samples')
    return trial


if __name__ == '__main__':
    import argparse
    cli = argparse.ArgumentParser(description=__doc__)
    cli.add_argument('control', type=Path)
    cli.add_argument('replay', type=Path)
    cli.add_argument('--strict-motion', dest='strict', action='store_true')
    compare(**vars(cli.parse_args()))
