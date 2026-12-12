"""Check an interrupted return after an actual game restart."""
import re
import sys
from math import dist
from pathlib import Path

from check_bucket import STEP, KEY, after, checkpoint, entities
from check_interruption import dismissal
from worker_paths import identify_worker, require, runner, samples, track


def compare(control, replay):
    trip = runner(control, challenge='interrupt', require_plan=True)
    identity, duty = checkpoint(control, trip, returning=True)
    log, rows = samples(replay)
    original = (control/'game.log').read_text()
    require(not re.search(r'^RUNNER (alarm|reopened|pickup|recall|accepted|detached|saved|poured|walk|home) ',
                          log, re.M), 'Restart repeated or replaced the original job')
    require(re.findall(r'^RUNNER restored (.*)$',log,re.M)==[
        f"220 pickup={trip['pickup']} tile={duty['Stand']} slow=True"], 'Wrong restored walk')
    (tick, before, stock), = re.findall(r'^RUNNER refund (\d+) stock=(\d+) after=(\d+)$',log,re.M)
    returned = int(tick)
    require(int(stock)==int(before)+1 and re.findall(r'^RUNNER released (\d+)$',log,re.M)==[tick],
            'Expected one physical return and release')
    actor = identify_worker(log,rows,STEP,STEP,returned,returned)
    dismissal(log,rows,actor,STEP,returned,'16',restored=True)
    path = track(rows,actor,'water')
    require([r[0] for r in path]==list(range(STEP+4,3201,4)), 'Missing traffic')
    require(dist(path[0][1:3],next(r[1:3] for r in trip['path'] if r[0]==STEP+4))<.001,
            'Checkpoint moved')
    require(dist(next(p[1:3] for p in path if p[0]==returned),(-.5,17.5))<.25,
            'Water returned away from the original tank')
    mark, = map(int,re.findall(r'^RUNNER mark (\d+)$',log,re.M))
    load, = map(int,re.findall(r'^RUNNER resumed (\d+) logs=2$',log,re.M))
    end = min(int(r['step']) for r in rows if r['flag']=='2')
    require(340<=mark<load<end, 'Wrong work order after reopening')
    employees = [r for r in rows if mark<=int(r['step'])<=end and r['post']=='16']
    logger, = {r['beaver'] for r in employees}
    require([int(r['step']) for r in employees]==list(range(mark,end+1,4)) and
            all(int(r['logs'])==2*int(load<=int(r['step'])<end) for r in employees) and
            dist((float(employees[-1]['x']),float(employees[-1]['y'])),(-.5,16.1))<.25,
            'Missing native logs at the reopened flag')
    final = entities(replay/'aftermath.timber')
    require(identity in final and not any(KEY in c for c in final.values()),
            'Missing original carrier or outstanding job')
    for name, start, count in [('trees.csv', STEP, 104300), ('deposits.csv', STEP//4, 7680)]:
        data=after(replay,name,0)
        require(len(data)==count and data==after(control,name,start),f'{name} diverged')
    def lines(text, tag):
        return [line for line in text.splitlines() if line.startswith(tag)]
    require(lines(log,'GROVE wind ')==lines(original,'GROVE wind ')[STEP//4:] and
            lines(log,'GROVE death ')==lines(original,'GROVE death '),'Weather or mortality changed')
    def positions(text):
        return {int(v[2]):tuple(map(float,v[3:6]))
                for v in map(str.split,text.splitlines()) if v[:2]==['RUNNER','position']}
    first, second = positions(original), positions(log)
    drift = max(dist(first[t],second[t]) for t in first.keys() & second.keys())
    print('Return observations',len(first.keys() & second.keys()),'max drift',drift)
    print('Verified one returned bucket, two delivered logs and identical tree and ash observations')
    print('Return steps',trip['returned'],returned,'log deliveries',trip['delivered'],end,
          'original carrier rehired after reload',actor==logger)


if __name__=='__main__':
    compare(*map(Path,sys.argv[1:]))
