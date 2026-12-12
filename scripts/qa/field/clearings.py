"""Check the equal-duration windows and export compact tree event timelines."""
import csv
from collections import Counter, defaultdict
import json
from pathlib import Path
import sys

CUTS={'flat':[], 'stand':[], 'east':[23], 'north':[38], 'corner':[23,38], 'line':[23,24]}


def read(file):
    with file.open() as f:
        yield from csv.DictReader(f)


def reference(dir):
    active=set()
    for r in read(dir/'trees.csv'):
        t=int(r['step'])//4
        if t>500:
            return
        i=int(r['tile'])
        lit=float(r['rate'])>0
        if lit!=(i in active):
            yield t,i,int(lit)
            active.symmetric_difference_update([i])


def export(root, full, out):
    trees={int(r['x'])+16*int(r['y']):float(r['growth']) for r in read(root/'ridge.csv')}
    ridge=[i for i,r in enumerate(read(root/'relief.csv')) if i in trees and int(r['height'])==4]
    assert len(trees)==66 and len(ridge)==7
    events=defaultdict(list)
    for r in read(root/'events.csv'):
        key=int(r['offset']),int(r['seed']),r['plan']
        events[key].append([int(r[k]) for k in ('tick','tile','lit','exhausted')])
    runs={}
    totals=defaultdict(Counter)
    for r in read(root/'clearings.csv'):
        offset,seed,plan=int(r['offset']),int(r['seed']),r['plan']
        key=offset,seed,plan
        cut=CUTS[plan]
        assert int(r['cut'])==len(cut) and all(trees[i]==1 for i in cut)
        assert offset in range(0,421,30) and seed in (21,22) and (seed==22 or not cut)
        changes=events.pop(key)
        assert changes[0][:3]==[11,seed,1] and changes==sorted(changes)
        burning,lost,reached=set(),set(),set()
        switches=[]
        for t,i,lit,dead in changes:
            assert 1<=t<=500 and i in trees and i not in cut
            assert lit in (0,1) and dead in (0,1)
            assert i not in lost or dead and not lit
            if lit!=(i in burning):
                switches.append((t,i,lit))
            if lit:
                burning.add(i)
                reached.add(i)
            else:
                burning.discard(i)
            if dead:
                lost.add(i)
        assert len(burning)==int(r['burning']) and len(lost)==int(r['exhausted'])
        assert len(reached)==int(r['ignited'])
        if offset==240 and not cut:
            case='flat' if plan=='flat' else 'ridge'
            assert switches==list(reference(full/f'{case}-{seed}'))
        totals[seed,plan].update(dict(escaped=int(len(reached)>1),reached=len(reached),lost=len(lost),
                                     active=int(bool(burning)),standing=66-len(lost)-len(cut)))
        name=f'{offset}-{seed}-{plan}'
        assert name not in runs
        runs[name]=changes
    assert len(runs)==120 and not events
    for key,v in totals.items():
        print(key,dict(v))
    data=dict(trees=sorted(trees),ridge=ridge,cuts=CUTS,runs=runs)
    out.write_text('const ridgeData = '+json.dumps(data,separators=(',',':'))+'\n')


if __name__=='__main__':
    export(*map(Path,sys.argv[1:]))
