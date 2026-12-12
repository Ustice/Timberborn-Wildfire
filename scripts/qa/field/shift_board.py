"""Publish only the measured fire, cargo and timing summaries of a verified shift."""
import csv
import json
from pathlib import Path
import re
import sys

from check_full_shift import audit
from compare_trials import match_start, match_trees
from restart_board import timings
from worker_paths import require


def measure(folder, expected, replay=None):
    first, later, restart = audit(folder, replay)
    log = (folder/'game.log').read_text()
    require(len(later)==(2 if expected else 0), 'Unexpected watch policy')
    losses = [(int(t), int(tile)) for t,tile in re.findall(r'^GROVE death (\d+) (\d+) \d+$',log,re.M)]
    require(len(losses)==len(set(tile for _,tile in losses)) and
            f' deaths={len(losses)} alreadyDead=0' in log, 'Inconsistent deaths')
    require('GROVE native dead=20 ' in log, 'Wrong starting grove')
    with (folder/'trees.csv').open() as stream:
        spent = {int(r['tile']) for r in csv.DictReader(stream)
                 if r['step']=='3200' and float(r['spent'])>0}
    scorched = spent - {tile for _,tile in losses}
    require(f' scorched={len(scorched)} exhausted={len(losses)} ' in log, 'Inconsistent scorch count')
    require({tile for _,tile in losses}=={110,262,270} and
            scorched==(set() if expected else {238,269,271}), 'Unexpected damage around the third fire')
    ledger = []
    for action, step, old, new in re.findall(
            r'^RUNNER (pickup|refund) (\d+) stock=(\d+)(?: free=\d+)? after=(\d+)',log,re.M):
        delta = int(old) - int(new)
        require(delta == (1 if action=='pickup' else -1), 'Unbalanced water movement')
        ledger.append([int(step),int(old),int(new)])
    used = sum(old-new for _,old,new in ledger)
    require(used==1+sum(job['pour'] is not None for job in later) and
            len(ledger)==3+sum(1+int(job['returned'] is not None) for job in later), 'Wrong water cost')
    routes = [(int(n),float(ms)) for n,ms in re.findall(r'^ROUTE selected .* paths=(\d+) ms=([.\d]+)$',log,re.M)]
    require(len(routes)==len(later)+2, 'Missing route timings')
    save, = re.findall(r'^GROVE incident captured in Save at 220 ms=([.\d]+)$',log,re.M)
    return dict(first=first, later=later, restart=restart, deaths=len(losses), scorched=len(scorched), ledger=ledger, used=used, routes=routes,
                timing=timings(log,0), save=float(save))


def export(stay, replay, once, output):
    match_start(stay, once)
    watch, stop = measure(stay, True, replay), measure(once, False)
    require(watch['later'][0]['returned'] and watch['later'][1]['pour'] and watch['deaths']==3,
            'The recorded shift no longer matches the published story')
    matched = match_trees(stay, once, min(watch['first']['wet'],stop['first']['wet']))
    data = dict(stay=watch, once=stop, matched=matched)
    output.write_text('const shiftTrial=' + json.dumps(data,separators=(',',':')) + '\n')


if __name__=='__main__':
    export(*map(Path,sys.argv[1:]))
