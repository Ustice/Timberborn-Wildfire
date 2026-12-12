"""Check the stock race at pickup, including a refusal with no water movement."""
import csv
import json
from math import dist
from pathlib import Path
import re
import sys

from worker_paths import identify_worker, require, samples


def demand(directory):
    log, rows = samples(directory)

    def event(prefix, pattern):
        line, = [row for row in log.splitlines() if row.startswith(prefix + ' ')]
        m = re.fullmatch(prefix + ' ' + pattern, line)
        require(m, 'Unexpected ' + prefix)
        return tuple(map(int, m.groups()))

    minimum, stock, free, held = event('DEMAND held', r'200 minimum=(120|20) stock=(\d+) free=(\d+) reserved=(\d+) left=20')
    start, end = event('DEMAND released', r'240 before=(\d+) after=(\d+)')
    require(stock >= free > 120 and free - held == 20 and end - start == held, 'Wrong competing reservation')
    require(log.index('DEMAND held ') < log.index('RUNNER refused ') < log.index('DEMAND released '),
            'Reservation was not active during refusal')
    event('RUNNER alarm', '44')
    accepted, = event('RUNNER accepted', r'(\d+)')
    waiting, = event('RUNNER waiting', r'(\d+) until=200')
    event('RUNNER refused', '200 free=20')
    home, = event('RUNNER home', r'(\d+)')
    mark, = event('RUNNER mark', r'(\d+)')
    resumed, = event('RUNNER resumed', r'(\d+) logs=2')
    require(44 <= accepted < waiting < 200 < home < mark < resumed, 'Wrong trip order')
    require('RUNNER refund ' not in log and 'RUNNER recall ' not in log, 'Unexpected refund or recall')

    first, second = log.split('RUNNER refused 200 free=20')
    chosen = re.findall(r'^ROUTE selected (.*) paths=(\d+) ms=([\d.]+)$', log, re.M)
    require(len(chosen) == 2 and chosen[0][0] == 'tile=142 tap=(25.50, 4.00, 17.50)', 'Wrong first choice')
    require('ROUTE selected ' in first and 'ROUTE selected ' in second, 'Did not replan at refusal')
    require('ROUTE supply at=(25, 18, 4) free=20 eligible=False' in second, 'First tank remained eligible')
    require('ROUTE option tap=(25.50, 4.00, 17.50)' not in second, 'Planned against protected stock')
    low = minimum == 20
    require(f'ROUTE supply at=(23, 18, 4) free=30 eligible={low}' in second, 'Wrong reserve at the small tank')
    with (directory / 'trees.csv').open() as f:
        trees = {int(r['step']): r for r in csv.DictReader(f) if r['tile'] == '110'}
    wet = next((t for t, r in trees.items() if float(r['water']) > 0), None)
    if low:
        require(chosen[1][0] == 'tile=142 tap=(23.50, 4.00, 17.50)' and 'RUNNER cancelled ' not in log,
                'Expected the small tank to win')
        pickup, = event('RUNNER pickup', r'(\d+) stock=30 free=30 after=29 slow=True')
        pour, = event('RUNNER poured', r'(\d+) at=\([^)]+\) tile=110 volume=0\.2')
        require(200 < pickup < pour < home and wet == pour + 8, 'Missing alternate delivery')
        require(float(trees[pour]['rate']) > 0 and abs(float(trees[wet]['water']) - .2) < .00001, 'Wrong pour')
    else:
        require(chosen[1][0] == 'tile= tap=' and 'ROUTE option ' not in second, 'Unsafe route selected')
        event('RUNNER cancelled', '200 empty=True')
        require(wet is None and 'RUNNER pickup ' not in log and 'RUNNER poured ' not in log, 'Water spent despite reserve')
        pickup = pour = 200  # empty carrying interval

    actor = identify_worker(log, rows, accepted, pickup, pour, home)
    worker = {int(r['step']): r for r in rows if r['beaver'] == actor}
    def position(t):
        return float(worker[t]['x']), float(worker[t]['y'])
    require(all(dist(position(t), (-.5, 17.5)) < .25 for t in range(waiting, 201, 4)),
            'Worker did not wait at the original tap')
    require(dist(position(home), (-.5, 15.5)) < .25, 'Did not reach the donor flag')
    if low:
        require(dist(position(pickup), (-2.5, 17.5)) < .25 and dist(position(pour), (14.5, 4.5)) < .25,
                'Wrong tap or pour location')
    delivery = next(t for t, r in worker.items() if r['flag'] == '2')
    require(resumed < delivery and all(worker[t]['post'] == '16' for t in range(accepted, delivery+1, 4)),
            'Worker left the donor flag')
    require(all(int(worker[t]['logs']) == (2 if resumed <= t < delivery else 0) for t in range(home, delivery+1, 4)),
            'Timber delivery missing')
    counts = re.findall(r'^GROVE outcome .* deaths=(\d+) alreadyDead=0$',log,re.M)
    require(len(counts) == 1 and int(counts[0]) == len(re.findall(r'^GROVE death ',log,re.M)), 'Missing losses')
    return dict(minimum=minimum, stock=stock, free=free, held=held, pickup=pickup if low else None,
                pour=pour if low else None, wet=wet, home=home, delivered=delivery, losses=int(counts[0]),
                paths=int(chosen[1][1]), ms=float(chosen[1][2]))


def compare(high, low, output):
    from compare_trials import match_start, match_trees
    match_start(high, low)
    keep, send = demand(high), demand(low)
    require((keep['minimum'], send['minimum']) == (120, 20), 'Expected high and low reserves')
    require(keep['stock'] == send['stock'] == keep['free'] == send['free'] and keep['held'] == send['held'],
            'Different stock at pickup or preexisting reservations')
    matched = match_trees(high, low, send['wet'])
    data = dict(keep=keep, send=send, matched=matched)
    output.write_text('const reserveTrial=' + json.dumps(data, separators=(',', ':')) + '\n')


if __name__ == '__main__':
    if len(sys.argv) == 4:
        compare(*map(Path, sys.argv[1:]))
    elif len(sys.argv) == 2:
        print(demand(Path(sys.argv[1])))
    else:
        raise SystemExit('Expected RUN or HIGH LOW OUTPUT.js')
