"""Read native save receipts locally. Never include entity IDs in the report."""
import json
import re
import sys
from math import dist
from pathlib import Path
from zipfile import ZipFile

from worker_paths import require, runner, samples, track

STEP = 220
UNIT = {'Good': 'Water', 'Amount': 1}
KEY = 'Wildfire.LoadedWalkV1'


def entities(path):
    with ZipFile(path) as archive:
        world = json.loads(archive.read('world.json'))
    return {row['Id']: row['Components'] for row in world['Entities']}


def checkpoint(control, trip, returning=False):
    actors = entities(control / 'bucket.timber')
    [identity] = [key for key, c in actors.items() if KEY in c]
    worker = actors[identity]
    duty = worker[KEY]
    require(duty['Step'] == STEP and duty['Pickup'] == trip['pickup'], 'Wrong saved runner phase')
    require(worker['BehaviorManager']['RunningExecutorId'] == 'RunnerTrip' and
            worker['BehaviorManager']['RunningBehavior'] == duty['Flag'] + ':RunnerOffer',
            'Worker does not own the executor')
    require(duty.get('Returning',False) == returning,'Wrong saved trip leg')
    if returning:
        require(not worker.get('Worker',{}).get('Workplace') and
                actors[duty['Flag']]['PausableBuilding']['Paused'], 'Expected a dismissed carrier')
    else:
        require(duty['Flag']==worker['Worker']['Workplace'],'Wrong employer')
    require(worker['GoodCarrier']['CarriedGood'] == {'GoodAmount': UNIT, 'Type': 'Available'},
            'Missing water in native hands')
    held = worker['GoodReserver']['CapacityReservation']
    require(held['GoodAmount'] == UNIT and held['Inventory'] == duty['Source'] and
            held['FixedAmount'] and not held['ConsumeGood'], 'Wrong return slot')
    tank, slot = duty['Source'].split(':')
    require(slot == 'Stockpile' and 'Inventory:Stockpile' in actors[tank], 'Missing source tank')
    tile = duty['Stand']
    destination = {'X': 25.5,'Y': 4,'Z': 17.5} if returning else {'X':26.5+tile%32,'Y':3,'Z':.5+tile//32}
    require(tile in (78,109,111,142) and worker['Walker']['CurrentDestination']['Position']==destination,
            'Wrong walking destination')
    p = worker['Character']['Position']
    # Position samples are taken before native movement finishes the tick.
    # Saving finishes it, so this is the next observation in the control.
    next_pos = next((x,y) for t,x,y,n in trip['path'] if t == STEP+4 and n == 1)
    require(dist((p['X']-26, p['Z']), next_pos) < .001, 'Checkpoint is not on the recorded walk')
    return identity, duty


def after(directory, name, start):
    with (directory / name).open() as f:
        next(f)
        return [row for row in f if int(row.split(',', 1)[0]) > start]


def compare(control, replay, strict_motion=False):
    trip = runner(control, require_plan=True)
    identity, duty = checkpoint(control, trip)
    original = (control / 'game.log').read_text()
    log, rows = samples(replay)
    def lines(text, key):
        return [line for line in text.splitlines() if line.startswith(key)]
    require(lines(log, 'RUNNER restored ') == [
        f"RUNNER restored {STEP} pickup={trip['pickup']} tile={duty['Stand']} slow=True"
    ], 'Missing loaded worker')
    require(not re.search(r'^RUNNER (pickup|alarm|accepted|recall|refund|saved) ', log, re.M), 'Duplicate work')
    require(lines(log, 'GROVE wind ') == lines(original, 'GROVE wind ')[STEP//4:], 'Weather diverged')
    def event(key):
        [line] = lines(log, 'RUNNER ' + key + ' ')
        return int(line.split()[2])
    pour, home, mark, resumed = map(event, ['poured', 'home', 'mark', 'resumed'])
    require(pour == trip['pour'] and home == trip['home'] and home < mark < resumed,
            'Different delivery or return timing')
    positions = lines(log, 'RUNNER position ')
    expected = [p for p in lines(original, 'RUNNER position ') if int(p.split()[2]) > STEP]
    require(len(positions) == len(expected) == (home-STEP)//4, 'Missing worker observations')
    actors = {r['beaver'] for r in rows}
    error = 0
    previous = None
    points = []
    for p, q in zip(positions, expected):
        _, _, step, x, y, z, amount = p.split()
        other = q.split()
        require(other[2] == step and amount == other[-1] == str(int(int(step) <= pour)), 'Changed bucket')
        point = tuple(map(float, [x,y,z]))
        reference = tuple(map(float, other[3:6]))
        drift = dist(point, reference)
        # The game restarts native motion from the saved position. Require
        # identical origin and keep divergence within one observed stride.
        if previous is None:
            require(drift < .00002, 'Loaded position differs from the save')
        else:
            require(drift <= dist(reference, previous) + .00002, 'Drift exceeds a control stride')
        previous = reference
        error = max(error, drift)
        points.append((int(step), point, reference, drift))
        actors &= {r['beaver'] for r in rows if r['step'] == step and r['water'] == amount and
                   (amount == '0' or r['slowed'] == '1') and
                   dist(point, (float(r['x'])+26, float(r['y']), float(r['height'])+3)) < .00002}
    require(len(actors) == 1, 'Missing or ambiguous restored carrier')
    tile = duty['Stand']
    stand = (26.5 + tile%32, .5 + tile//32, 3)
    require(dist(next(p for t,p,_,_ in points if t == pour), stand) < .25 and
            dist(points[-1][1], points[-1][2]) < .01, 'Wrong pour or return position')
    logs = track(rows, actors.pop(), 'logs')
    delivered = next(int(r['step']) for r in rows if r['flag'] == '2')
    require(delivered == trip['delivered'] and resumed == trip['resumed'], 'Logging timing changed')
    require(resumed < delivered and [t for t,_,_,_ in logs] == list(range(STEP+4,3201,4)) and
            all(n == (2 if resumed <= t < delivered else 0) for t,_,_,n in logs if home <= t <= delivered),
            'Resumed worker did not deliver both logs')
    final = entities(replay / 'aftermath.timber')[identity]
    require(KEY not in final and final['Worker']['Workplace'] == duty['Flag'], 'Job was not cleared')
    for name, start, count in [('trees.csv', STEP, 104300), ('deposits.csv', STEP//4, 7680)]:
        observed = after(replay, name, 0)
        require(len(observed) == count and observed == after(control, name, start), f'{name} mismatch')
        print(f'Identical {name} readings after reload: {count}')
    require(lines(log, 'GROVE death ') == lines(original, 'GROVE death '), 'Mortality changed')
    print(f'One pickup before save, pour at {pour}, home at {home}, two logs at {delivered}, max drift {error:.7g}')
    if error >= .01:
        print('Native walk did not match within 0.01 tiles at every observation')
    if strict_motion:
        require(error < .01, 'Resumed native motion diverged from the control')
    return points


if __name__ == '__main__':
    import argparse
    cli = argparse.ArgumentParser(description=__doc__)
    cli.add_argument('control', type=Path)
    cli.add_argument('replay', type=Path)
    cli.add_argument('--strict-motion', action='store_true')
    compare(**vars(cli.parse_args()))
