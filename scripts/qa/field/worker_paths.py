"""Reconcile a worker's inventory with observed positions before exporting a local path."""
import csv
import json
from math import dist, floor
import re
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


def check_route(log, path, pickup, unload, challenge, target=110):
    def local(tap):
        x, height, y = map(float, tap.split(', '))
        return x - 26, y

    options = re.findall(r'^ROUTE option tap=\(([^)]+)\) tile=(\d+) fetch=(\S+) carry=(\S+) home=(\S+)$', log, re.M)
    choices = re.findall(r'^ROUTE selected tile=(\d+) tap=\(([^)]+)\) paths=\d+ ms=\S+$', log, re.M)
    require(options and len(choices) == 1, 'Missing plan or route alternatives')
    tap, tile, *_ = min(options, key=lambda o: (float(o[2]) + 2 * float(o[3]), float(o[4])))
    require(choices[0] == (tile, tap), 'Selected route did not win')
    require(abs(int(tile) % 32 - target % 32) + abs(int(tile) // 32 - target // 32) == 1,
            'Expected a neighboring stand')
    by_step = {t: (x, y) for t, x, y, _ in path}
    require(dist(by_step[pickup], local(tap)) < .25, 'Pickup away from chosen tap')
    stand = (int(tile) % 32 + .5, int(tile) // 32 + .5)
    if challenge not in ('outage','demolition'):
        require(dist(by_step[unload], local(tap) if challenge else stand) < .25, 'Unloaded away from the chosen site')
    if challenge == 'recall':
        require(len({o[0] for o in options}) >= 2, 'Recall fixture did not test competing taps')
    else:
        small, = re.findall(r'^ROUTE supply at=\(23, 18, 4\) free=(\d+) eligible=False$', log, re.M)
        require(int(small)==30 if target==110 else 0 < int(small) <= 120, 'Small tank not protected')
        require(all(local(o[0])[0] != -2.5 for o in options), 'Protected tap offered')


def check_front(directory, log, path, pickup, turn, home):
    target = int(re.search(r'^ROUTE selected tile=(\d+)', log, re.M)[1])
    require('RUNNER waiting ' in log and pickup == 560 and pickup < turn, 'Missing delayed departure')
    positions = {t: (x, y) for t, x, y, _ in path if pickup <= t <= home}
    first = None
    seen = set()
    with (directory / 'trees.csv').open() as stream:
        for row in csv.DictReader(stream):
            t, tile = int(row['step']), int(row['tile'])
            if t not in positions:
                continue
            if tile == target:
                seen.add(t)
            if float(row['rate']) <= 0:
                continue
            if tile == target and first is None:
                first = t
            x, y = positions[t]
            require((floor(x), floor(y)) != (tile % 32, tile // 32), 'Worker sampled in burning tile')
    require(seen == set(positions) and first == turn, 'Turning point must match first flame at the stand')
    stand = (target % 32 + .5, target // 32 + .5)
    require(dist(positions[turn], stand) > 1, 'Worker already reached the burning stand')


def check_detour(directory, log, path, turn, unload):
    choices = re.findall(r'^ROUTE detour (\d+) blocked=(\d+) via=(-?\d+) paths=(\d+)(?: ms=\S+)?$', log, re.M)
    require(len(choices) == 1, 'Expected a single change of route')
    step, blocked, via, queries = map(int, choices[0])
    start = turn + 4
    require(start == 632 and blocked == 262, 'Wrong time or obstruction')
    batches = re.findall(r'^ROUTE batch (\d+) blocked=(\d+) paths=(\d+) ms=\S+$', log, re.M)
    if batches:
        readings = [tuple(map(int, row)) for row in batches]
        require([t for t, _, _ in readings] == list(range(start, start+16, 4)) and step == start+12,
                'Expected four consecutive detour batches')
        require(all(tile == blocked and 0 <= n <= 12 for _, tile, n in readings)
                and sum(n for _, _, n in readings) == queries, 'Invalid path query budget')
        require(re.findall(r'^RUNNER hold (\d+)$', log, re.M) == [str(start)], 'Wrong pause time')
        stopped = [(x,y,n) for t,x,y,n in path if start <= t <= step]
        require(len(stopped) == 4 and len(set(stopped)) == 1 and stopped[0][2] == 1,
                'Worker moved or dropped water during search')
    else:
        require(step == start and 'RUNNER hold ' not in log, 'Missing detour search receipts')
    require(0 <= via < 512 and via != blocked and 2 <= queries <= 48, 'Invalid detour candidate')
    require(f'RUNNER walk {step} Waypoint Running' in log, 'No replacement path installed')
    with (directory / 'trees.csv').open() as f:
        fire = {int(r['step']) for r in csv.DictReader(f) if int(r['tile']) == blocked and float(r['rate']) > 0}
    require(fire and min(fire) == start and unload in fire, 'Return corridor did not catch fire as expected')
    point = (via % 32 + .5, via // 32 + .5)
    reached = [t for t, x, y, n in path if step < t < unload and n == 1 and dist((x,y), point) < .25]
    require(reached, 'Worker never took the selected detour with water')
    require(f'RUNNER walk {reached[0]} Refill ' in log, 'Worker did not continue to the tank from the waypoint')
    return dict(blocked=blocked, via=via, reroute=start, departed=step, reached=reached[0])


def identify_worker(log, rows, accepted, pickup, unload, home):
    positions = [line.split()[2:] for line in log.splitlines() if line.startswith('RUNNER position ')]
    require([int(p[0]) for p in positions] == list(range(accepted+4, home+1, 4)), 'Incomplete route')
    actors = {row['beaver'] for row in rows}
    for step, x, y, height, amount in positions:
        require(int(amount) == int(pickup < int(step) <= unload), 'Bucket changed outside transfer')
        actors &= {r['beaver'] for r in rows if r['step'] == step and r['water'] == amount and
                   abs(float(r['x']) + 26 - float(x)) < .00001 and abs(float(r['y']) - float(y)) < .00001 and
                   abs(float(r['height']) + 3 - float(height)) < .00001 and (amount == '0' or r['slowed'] == '1')}
    require(len(actors) == 1, 'Positions and cargo must identify a single worker')
    return actors.pop()


def runner(directory, expect_return=True, challenge=None, require_plan=False, pair=False):
    require(challenge in (None, 'recall', 'front', 'detour', 'interrupt', 'outage', 'demolition'), 'Unknown runner challenge')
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
    interrupted = challenge == 'interrupt'
    home, = event('released' if interrupted else 'home')
    require(stock >= free > (20 if challenge == 'recall' else 120) and after == stock-1, 'Missing or unauthorized withdrawal')
    if challenge:
        require('RUNNER poured ' not in log, 'Unexpected pour after recall')
        reason = {'interrupt':'workplace', 'recall':'drill', 'outage':'drill', 'demolition':'drill'}.get(challenge, 'flame')
        turn, = event('recall', ' reason='+reason)
        if challenge in ('recall', 'outage', 'demolition'):
            require(turn == pickup + 48, 'Wrong drill recall time')
        unload, before, restored = event('refund', r' stock=(\d+) after=(\d+)')
        require(turn < unload and restored == before+1, 'Invalid tank return')
    else:
        require('RUNNER recall ' not in log and 'RUNNER refund ' not in log, 'Unexpected recall')
        unload, = event('poured', r' at=\([^)]+\) tile=110 volume=0\.2')
    require(alarm == 44 and alarm <= accepted <= pickup < unload and
            (unload == home if interrupted else unload < home), 'Wrong trip order')
    actor = identify_worker(log,rows,accepted,pickup,unload,home)
    with (directory / 'trees.csv').open() as f:
        trees = {int(row['step']): row for row in csv.DictReader(f) if row['tile'] == '110'}
    path = track(rows, actor, 'water')
    require([p[0] for p in path] == list(range(4, 3201, 4)), 'Incomplete work history')
    if 'ROUTE option tap=' in log or challenge or require_plan:
        check_route(log, path, pickup, unload, challenge)
    info = dict(alarm=alarm, accepted=accepted, pickup=pickup, home=home, stock=stock, after=after)
    if challenge:
        require(all(float(r['water']) == 0 for r in trees.values()), 'Wet tree despite recall')
        by_step = {t: (x, y) for t, x, y, _ in path}
        require(dist(by_step[pickup], by_step[turn]) > 5, 'No loaded walk before recall')
        if challenge in ('outage','demolition'):
            from check_outage import verify
            verify(log, by_step, turn, unload, before, restored, demolished=challenge == 'demolition')
        else:
            require(dist(by_step[pickup], by_step[unload]) < .25, 'Water did not return to the tap')
        if challenge in ('front', 'detour'):
            check_front(directory, log, path, pickup, turn, home)
        if challenge == 'detour':
            info.update(check_detour(directory, log, path, turn, unload))
        info.update(turn=turn, returned=unload, before=before, restored=restored)
    else:
        wet = min(t for t, r in trees.items() if float(r['water']) > 0)
        require(wet == unload + 8 and abs(float(trees[wet]['water']) - .2) < .00001, 'Missing clean water at the tree')
        require(float(trees[unload]['rate']) > 0, 'The pine was no longer burning')
        info.update(pour=unload, wet=wet)
    end = home
    if expect_return:
        mark, = event('mark')
        resumed, = event('resumed', r' logs=2')
        if pair:
            post, = {r['post'] for r in rows if r['beaver'] == actor}
            require(post in ('16','24'), 'Worker left the donor flag')
            column = 'north' if post == '24' else 'flag'
            start, = {int(r[column]) for r in rows if int(r['step']) == home}
            end = next(int(r['step']) for r in rows if int(r['step']) > resumed and int(r[column]) == start+2)
            info['post'] = int(post)
        else:
            column = 'flag'
            if interrupted:
                post, = {r['post'] for r in rows if r['beaver']==actor and int(r['step'])==turn-4}
                column = 'north' if post=='24' else 'flag'
            end = next(int(r['step']) for r in rows if r[column] == '2')
        require(home < mark < resumed < end, 'Timber job did not follow the response')
        logger = actor
        if interrupted:
            from check_interruption import reconcile
            logger = reconcile(log,rows,actor,info,mark,resumed,end)
            info['sameWorker'] = actor == logger
            info['released'] = info.pop('home')
        logs = track(rows, logger, 'logs')
        require(all(n == (2 if resumed <= t < end else 0) for t, _, _, n in logs if home <= t <= end),
                'The assigned worker did not deliver both logs')
        info.update(mark=mark, resumed=resumed, delivered=end)
        if pair:
            from two_flags import verify
            verify(log, rows, actor, info, pair)
    info['path'] = [point for point in path if alarm <= point[0] <= end]
    return info


if __name__ == '__main__':
    if len(sys.argv)==3 and sys.argv[2]=='--reserve':
        from check_demand import demand
        print('Verified reserve at pickup and return to logging', demand(Path(sys.argv[1])))
    elif len(sys.argv)==3 and sys.argv[2]=='--backup':
        from check_backup import backup
        print('Verified two responders', backup(Path(sys.argv[1])))
    elif len(sys.argv)==3 and sys.argv[2]=='--stand-down':
        from check_backup import stood_down
        print('Verified stand-down', stood_down(Path(sys.argv[1])))
    elif len(sys.argv) == 3 and sys.argv[2] == '--outage-delivery':
        from check_outage import delivered
        directory = Path(sys.argv[1])
        result = runner(directory, require_plan=True)
        delivered((directory / 'game.log').read_text(), result)
        del result['path']
        print('Verified delivery after storage outage', result)
    elif len(sys.argv) == 2 or (len(sys.argv) == 3 and sys.argv[2] in ('--recall', '--front', '--detour', '--interrupt', '--demolition', '--outage', '--dispatch', '--pair', '--busy')):
        mode = sys.argv[2] if len(sys.argv) == 3 else '--dispatch'
        pair = mode[2:] if mode in ('--pair','--busy') else None
        result = runner(Path(sys.argv[1]), challenge=None if mode == '--dispatch' or pair else mode[2:], pair=pair,
                        require_plan=len(sys.argv) == 3)
        del result['path']
        print('Verified bucket accounting and return to logging', result)
    elif len(sys.argv) == 4:
        with (grove / 'forest.csv').open() as f:
            trees = [[int(r['x'])+8, int(r['y'])+2, int(r['dead'])] for r in csv.DictReader(f) if float(r['growth']) > 0]
        data = {'fire': runner(Path(sys.argv[1])), 'wood': recovery(Path(sys.argv[2])), 'trees': trees}
        Path(sys.argv[3]).write_text('const workerPaths=' + json.dumps(data, separators=(',', ':')) + '\n')
    else:
        raise SystemExit('Expected RUNNER [--dispatch | --reserve | --recall | --front | --detour | --interrupt | --demolition | --outage | --outage-delivery | --backup | --stand-down | --pair | --busy | RECOVERY OUTPUT.js]')
