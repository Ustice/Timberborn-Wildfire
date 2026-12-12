"""Shift six pond histories together across the recorded wind."""
import csv
import json
from pathlib import Path
import shutil
import sys
from outlets import basin,checked_runs,grove,irrigation,run

cases=('dry','plan0','plan1','plan6','plan13','plan18')
offsets=range(0,241,30)


def prepare(water,output):
    output.mkdir(parents=True,exist_ok=False)
    for file in ('forest.csv','wind.csv'):
        shutil.copyfile(grove/file,output/file)
    for name in cases:
        (output/name).mkdir()
        shutil.copyfile(water/name/'roots.csv',output/name/'roots.csv')


def forecast():
    with (grove/'wind.csv').open() as f:
        series=[(float(r['wind_x']),float(r['wind_z'])) for r in csv.DictReader(f)]
    assert len(series)==1200
    changes=[]
    for i,(u,v) in enumerate(series):
        if not i or (u,v)!=series[i-1]:
            changes.append([i,u,v])
    return changes


def same_history(case,reference,exact=False):
    for name in ('trees.csv','deposits.csv'):
        current=(case/'none'/name).read_bytes()
        previous=(reference/'none'/name).read_bytes()
        assert current.startswith(previous) and (not exact or current==previous), (case,name)


def audit(water,output,reference,dry,target):
    counts=checked_runs(output,[f'start-{s}/{name}' for s in offsets for name in cases])
    plans=(water/'plans.csv').read_text().splitlines()
    assert irrigation(water/'dry',[])==([0.]*801,[])
    for name in cases:
        assert (output/name/'roots.csv').read_bytes()==(water/name/'roots.csv').read_bytes()
        if name!='dry':
            index=int(name[4:])
            outlet,ticks=plans[index].split(':')
            history=basin(water/name,list(map(int,ticks.split(','))),int(outlet))
            public=json.loads((grove/'outlets-data.js').read_text().split('=',1)[1])[index]
            assert all(public[key]==value for key,value in history.items())
    trials=[]
    for seconds in offsets:
        row=[]
        for name in cases:
            key=f'start-{seconds}/{name}'
            case=output/key
            assert (case/'roots.csv').read_bytes()==(water/name/'roots.csv').read_bytes()
            if name=='dry':
                same_history(case,dry/f'start-{seconds}')
            elif seconds==240:
                same_history(case,reference/name,True)
            fire=run(case,'none',0,extra=800)
            assert counts[key]==(str(fire['lost']),str(fire['burning']))
            row.append(fire)
        print(seconds,[(r['lost'],r['burning']) for r in row],flush=True)
        trials.append(row)
    data=dict(wind=forecast(),plans=[None,*[int(s[4:]) for s in cases[1:]]],trials=trials)
    target.write_text('const pondWinds='+json.dumps(data,separators=(',',':'))+'\n')


if __name__=='__main__':
    if not __debug__:
        raise RuntimeError('Enable assertions')
    {'prepare':prepare,'audit':audit}[sys.argv[1]](*map(Path,sys.argv[2:]))
