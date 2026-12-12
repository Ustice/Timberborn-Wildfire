"""Vary a single inlet across all six cells of a pond with fixed banks."""
import csv
import json
from pathlib import Path
import re
import shutil
import sys

grove=Path(__file__).resolve().parent
sys.path.insert(0,str(grove.parents[2]/'scripts/qa/field'))
from crew_pond import irrigation, routes, run, starts


def plans(native):
    arrivals=routes(native)['bucket0']
    for start in starts:
        for units in (1,2):
            for outlet in range(6):
                yield outlet,[start+tick for tick in arrivals[:units]]


def prepare(native,folder):
    folder.mkdir(parents=True,exist_ok=False)
    shutil.copyfile(native/'arrivals.csv',folder/'arrivals.csv')
    with (folder/'plans.csv').open('x') as f:
        for outlet,arrivals in plans(native):
            print(str(outlet)+':'+','.join(map(str,arrivals)),file=f)


def inputs(folder,burns):
    burns.mkdir(parents=True,exist_ok=False)
    for i in range(36):
        trial=burns/f'plan{i}'
        trial.mkdir()
        shutil.copyfile(folder/trial.name/'roots.csv',trial/'roots.csv')
    for file in ('forest.csv','wind.csv'):
        shutil.copyfile(grove/file,burns/file)


def basin(case,arrivals,outlet):
    levels,events=irrigation(case,arrivals)
    changes=iter(events)
    next_change=next(changes,None)
    wet=set()
    masks=[]
    peak=0
    # Moisture at t reaches the combustion step at t+1.
    with (case/'strength.csv').open() as strengths,(case/'pond.csv').open() as depths:
        raw=csv.reader(strengths)
        ids=list(map(int,next(raw)))
        assert len(set(ids))==len(ids)==120
        cells=csv.reader(depths)
        assert next(cells)[3:]==[f'x{x}y{y}' for y in (9,10) for x in (11,12,13)]
        for t in range(801):
            while next_change and next_change[0]==t+1:
                _,tile,on=next_change
                (wet.add if on else wet.remove)(tile)
                next_change=next(changes,None)
            values=list(map(float,next(raw)))
            assert len(values)==len(ids) and all(v>=0 for v in values)
            assert wet=={i for i,v in zip(ids,values) if v>0}
            _,_,count,*water=next(cells)
            assert len(wet)==int(count)
            peak=max(peak,len(wet))
            mask=sum(1<<i for i,v in enumerate(water) if float(v)>0)
            if not masks or mask!=masks[-1][1]:
                masks.append([t,mask])
        assert next(raw,None) is next(cells,None) is next_change is None
        assert masks[:2]==[[0,0],[arrivals[0]+1,1<<outlet]]
        assert not wet and levels[-1]==0 and masks[-1][1]==0
    return dict(arrivals=arrivals,roots=events,peak=peak,pond=masks)


def checked_runs(burns,names):
    for file in ('forest.csv','wind.csv'):
        assert (grove/file).read_bytes()==(burns/file).read_bytes()
    log=(burns/'run.log').read_text()
    assert 'Exiting batchmode successfully' in log and 'Exception:' not in log and 'error CS' not in log
    order=re.findall(r'^POND (\S+)$',log,re.M)
    counts=re.findall(r'^FOREST Full none trees 140 exhausted \d+ core \d+ killed (\d+) active (\d+)',log,re.M)
    assert sorted(names)==sorted(order) and len(order)==len(counts)
    return dict(zip(order,counts))


def audit(native,folder,burns,reference,target):
    series=list(plans(native))
    assert (native/'arrivals.csv').read_bytes()==(folder/'arrivals.csv').read_bytes()
    assert (folder/'plans.csv').read_text().splitlines()==[
        str(i)+':'+','.join(map(str,ticks)) for i,ticks in series]
    counts=checked_runs(burns,[f'plan{i}' for i in range(len(series))])
    records=[]
    for i,(outlet,arrivals) in enumerate(series):
        trial=burns/f'plan{i}'
        case=folder/trial.name
        water=basin(case,arrivals,outlet)
        assert (trial/'roots.csv').read_bytes()==(case/'roots.csv').read_bytes()
        if outlet==0:
            old=reference/f'plan{i//12*12+2*(len(arrivals)-1)}'
            for file in ('roots.csv','pond.csv'):
                assert (old/file).read_bytes()==(case/file).read_bytes()
            for file in ('trees.csv','deposits.csv'):
                assert (trial/'none'/file).read_bytes().startswith((old/'none'/file).read_bytes())
        fire=run(trial,'none',0,extra=800)
        assert counts[trial.name]==(str(fire['lost']),str(fire['burning']))
        assert not fire['burning']
        records.append(dict(**fire,**water))
        print(i,water['peak'],fire['lost'],fire['events'][-1][0]+10,flush=True)
    target.write_text('const outletStudy='+json.dumps(records,separators=(',',':'))+'\n')


if __name__=='__main__':
    if not __debug__:
        raise RuntimeError('Enable assertions')
    {'prepare':prepare,'inputs':inputs,'audit':audit}[sys.argv[1]](*map(Path,sys.argv[2:]))
