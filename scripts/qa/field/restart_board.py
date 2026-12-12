"""Export only timing, policy and outcome measurements from two controlled restarts."""
import json
from math import ceil
from pathlib import Path
import re
from statistics import median
import sys

from check_backup_resume import STEP, compare, lines
from compare_trials import match_start, match_trees
from worker_paths import require


def timings(log, start):
    readings = lines(log, 'STAND data False ')
    require([int(r.split()[3]) for r in readings] == list(range(start+4, 3201, 4)),
            'Missing simulation timing')
    times = sorted(float(row.split()[-1]) for row in readings)
    require(all(0 <= t < 10000 for t in times), 'Invalid batch timing')
    return dict(count=len(times), median=median(times), p95=times[ceil(.95*len(times))-1], maximum=max(times))


def pair(control, replay, expected):
    trial = compare(control, replay)
    require(trial['enabled'] is expected, 'Unexpected policy order')
    baseline, result = trial['control'], trial['resumed']
    original = (control/'game.log').read_text()
    log = (replay/'game.log').read_text()
    capture, = re.findall(r'^GROVE incident captured in Save at 220 ms=(\d+\.\d+)$', original, re.M)
    route = re.findall(r'^ROUTE selected .* paths=(\d+) ms=(\d+\.\d+)$',log,re.M)
    require(len(route) == int(expected), 'Unexpected route search on reload')
    outcome, = re.findall(r'^GROVE outcome .* deaths=(\d+) alreadyDead=0$',log,re.M)
    require(int(outcome) == len(lines(log,'GROVE death ')), 'Inconsistent mortality')
    require('GROVE native dead=20 ' in original, 'Different starting grove')
    payload = dict(post='South' if trial['post']=='16' else 'North', deaths=int(outcome), refund=trial['refund'],
                   before=baseline['delivered' if expected else 'deliveries'], after=result['delivered'],
                   accepted=result.get('second'),
                   pickup=result.get('refill'), pour=result.get('pour'), wet=result.get('wet'),
                   drift=round(trial['drift'], 5),
                   saveMs=float(capture), routeMs=float(route[0][1]) if route else None,
                   routePaths=int(route[0][0]) if route else 0,
                   original=timings(original,0), replay=timings(log,STEP))
    return payload


def export(control, replay, standby, restored, output):
    match_start(control, standby)
    send = pair(control, replay, True)
    hold = pair(standby, restored, False)
    matched = match_trees(control, standby, send['wet'])
    data = dict(send=send, hold=hold, matched=matched)
    output.write_text('const restarted=' + json.dumps(data,separators=(',',':')) + '\n')


if __name__ == '__main__':
    export(*map(Path,sys.argv[1:]))
