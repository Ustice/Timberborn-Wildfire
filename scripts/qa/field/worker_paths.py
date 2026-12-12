"""Reconcile a worker's inventory with observed positions before exporting a local path."""
import csv
import json
import sys
from pathlib import Path

grove = Path(__file__).resolve().parents[3] / 'docs/research/grove'


def require(ok, message):
    if not ok:
        raise ValueError(message)


def samples(directory):
    log = (directory / 'game.log').read_text()
    require('STAND done' in log and 'Exception:' not in log and 'Shader error' not in log, 'Incomplete game')
    require((directory / 'completed-lock/lock.json').exists(), 'Unrestored session')
    with (directory / 'traffic.csv').open() as f:
        return log, list(csv.DictReader(f))


def track(rows, worker, cargo):
    return [[int(row['step']), round(float(row['x']), 3), round(float(row['y']), 3), int(row[cargo])]
            for row in rows if row['beaver'] == worker]


def recovery(directory):
    log, rows = samples(directory)
    carriers = {row['beaver'] for row in rows if int(row['logs'])}
    require(len(carriers) == 1 and 'GROVE recover marked 110 logs=1' in log, 'Expected one lumberjack')
    path = track(rows, carriers.pop(), 'logs')
    pickup = next(t for t, _, _, logs in path if logs)
    end = path[-1][0]
    require(f'GROVE recovered 110 carried=1 flag=1 ticks={end}' in log, 'Missing delivery')
    require([p[0] for p in path] == list(range(1, end + 1)), 'Missing lumberjack')
    for t, _, _, logs in path:
        require(logs == int(pickup <= t < end), 'Unexpected carried timber')
    for row in rows:
        require(int(row['piles']) == 0 and int(row['flag']) == int(int(row['step']) == end), 'Unexpected log stock')
    return {'pickup': pickup, 'end': end, 'path': path}


def runner(directory, expect_return=True):
    import re
    log, rows = samples(directory)

    def event(label, pattern=''):
        lines = [line for line in log.splitlines() if line.startswith('RUNNER ' + label + ' ')]
        require(len(lines) == 1, f'Expected exactly one {label}')
        match = re.fullmatch(r'RUNNER ' + label + r' (\d+)' + pattern, lines[0])
        require(match, f'Malformed {label}')
        return tuple(map(int, match.groups()))

    alarm, = event('alarm')
    accepted, = event('accepted')
    pickup, stock, free, after = event('pickup', r' stock=(\d+) free=(\d+) after=(\d+) slow=True')
    pour, = event('poured', r' at=\([^)]+\) tile=110 volume=0\.2')
    home, = event('home')
    require(alarm == 44 and alarm <= accepted <= pickup < pour < home, 'Wrong trip order')
    require(stock >= free > 120 and after == stock-1, 'Missing or unauthorized withdrawal')
    positions = [line.split()[2:] for line in log.splitlines() if line.startswith('RUNNER position ')]
    require([int(p[0]) for p in positions] == list(range(accepted+4, home+1, 4)), 'Incomplete route')
    actors = {row['beaver'] for row in rows}
    for step, x, y, height, amount in positions:
        require(int(amount) == int(pickup < int(step) <= pour), 'Bucket changed outside transfer')
        actors &= {r['beaver'] for r in rows if r['step'] == step and r['water'] == amount and
                   abs(float(r['x']) + 26 - float(x)) < .00001 and abs(float(r['y']) - float(y)) < .00001 and
                   abs(float(r['height']) + 3 - float(height)) < .00001 and (amount == '0' or r['slowed'] == '1')}
    require(len(actors) == 1, 'Positions and cargo must identify a single worker')
    actor = actors.pop()
    with (directory / 'trees.csv').open() as f:
        trees = {int(row['step']): row for row in csv.DictReader(f) if row['tile'] == '110'}
    wet = min(t for t, r in trees.items() if float(r['water']) > 0)
    require(wet == pour + 8 and abs(float(trees[wet]['water']) - .2) < .00001, 'Missing clean water at the tree')
    require(float(trees[pour]['rate']) > 0, 'The pine was no longer burning')
    path = track(rows, actor, 'water')
    require([p[0] for p in path] == list(range(4, 3201, 4)), 'Incomplete work history')
    info = dict(alarm=alarm, accepted=accepted, pickup=pickup, pour=pour, wet=wet, home=home, stock=stock, after=after)
    end = home
    if expect_return:
        mark, = event('mark')
        resumed, = event('resumed', r' logs=2')
        end = next(int(r['step']) for r in rows if r['flag'] == '2')
        require(home < mark < resumed < end, 'Timber job did not follow the response')
        logs = track(rows, actor, 'logs')
        require(all(n == (2 if resumed <= t < end else 0) for t, _, _, n in logs if home <= t <= end),
                'The responder did not carry both logs to the flag')
        info.update(mark=mark, resumed=resumed, delivered=end)
    info['path'] = [point for point in path if alarm <= point[0] <= end]
    return info


if __name__ == '__main__':
    if len(sys.argv) == 2:
        result = runner(Path(sys.argv[1]))
        del result['path']
        print('Verified one worker through the return to logging', result)
    elif len(sys.argv) == 4:
        with (grove / 'forest.csv').open() as f:
            trees = [[int(r['x'])+8, int(r['y'])+2, int(r['dead'])] for r in csv.DictReader(f) if float(r['growth']) > 0]
        data = {'fire': runner(Path(sys.argv[1])), 'wood': recovery(Path(sys.argv[2])), 'trees': trees}
        Path(sys.argv[3]).write_text('const workerPaths=' + json.dumps(data, separators=(',', ':')) + '\n')
    else:
        raise SystemExit('Expected RUNNER [RECOVERY OUTPUT.js]')
