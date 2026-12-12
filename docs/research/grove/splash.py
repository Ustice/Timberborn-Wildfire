"""Follow every delivered fraction through surface flow, soil and fuel."""
from collections import defaultdict
import csv
import json
from pathlib import Path
import struct
import sys
from outlets import checked_runs,run
from crew_pond import starts,limits,plans,routes


def single(text):
    # Native depths round-trip as float in Unity, then the field adapter
    # widens them to double for combustion.
    return struct.unpack('f',struct.pack('f',float(text)))[0]


def contacts(case,arrivals):
    depths={}
    spread=[]
    totals=defaultdict(float)
    with (case/'contacts.csv').open() as f:
        rows=csv.reader(f)
        assert next(rows)==['step','tile','depth']
        for step,tile,value in rows:
            tick,i=int(step)//4,int(tile)
            assert str(tick*4)==step and 0<=i<512 and 0<=tick<1600
            assert (tick,i) not in depths
            v=single(value)
            assert 0<v<=1
            depths[tick,i]=v
            totals[tick]+=v
    assert min(totals)==arrivals[0]+1 and max(totals)<1599
    assert depths[arrivals[0]+1,110]==single(.2)
    for tick in range(1,1600):
        delta=totals[tick]-totals[tick-1]
        added=.2*arrivals.count(tick-1)
        # This patch has open boundaries. Evaporation and drainage can
        # remove water even on the same tick as a delivery.
        assert -1e-5<=added-delta<=totals[tick-1]+1e-5,(case,tick,added,delta)
        if added:
            assert depths[tick,110]>=single(.2)
    previous=set()
    by_tick=defaultdict(set)
    for t,i in depths:
        by_tick[t].add(i)
    for t in range(1600):
        now=by_tick[t]
        for i in sorted(now^previous):
            spread.append([t+1,i,int(i in now)])
        previous=now
    return depths,spread


def roots(case):
    events=[]
    state={}
    with (case/'roots.csv').open() as f:
        for row in csv.DictReader(f):
            step,tile=int(row['step']),int(row['tile'])
            assert step%4==0 and 0<=step<6400
            assert row['alive']=='True' and row['moist']==row['soil']
            wet=row['moist']=='True'
            if step==0:
                assert not wet and tile not in state
            else:
                assert len(state)==120 and state[tile]!=wet
                events.append([step//4+1,tile,int(wet)])
            state[tile]=wet
    assert len(state)==120 and not any(state.values())
    return events


def audit(native,folder,target):
    series=plans(routes(native))
    counts=checked_runs(folder,[f'plan{i}' for i in range(len(series))])
    trials=[]
    schedules={}
    for i,(_,limit,method,arrivals) in enumerate(series):
        case=folder/f'plan{i}'
        depths,spread=contacts(case,arrivals)
        # Shorter orders must agree with the full route up to the next
        # delivery, and delaying dispatch only shifts the water history.
        first=arrivals[0]
        shifted={(t-first,tile):value for (t,tile),value in depths.items()}
        key=limit,method
        if key in schedules:
            assert schedules[key]==shifted
        else:
            schedules[key]=shifted
            if limit!=30:
                full=folder/f'plan{10+i%2}'
                ticks=series[10+i%2][-1]
                longer,_=contacts(full,ticks)
                def prefix(trial):
                    return {k:v for k,v in trial.items() if k[0]<=ticks[limit]}
                assert prefix(depths)==prefix(longer)
        fire=run(case,'none',0,extra=800,depths=depths)
        assert counts[case.name]==(str(fire['lost']),str(fire['burning']))
        events=roots(case)
        if limit==1 and method=='bucket1':
            for name in ('contacts.csv','roots.csv','none/trees.csv','none/deposits.csv','result.csv'):
                assert (case/name).read_bytes()==(folder/f'plan{i-1}'/name).read_bytes()
        trials.append(dict(**fire,roots=events,spread=spread,arrivals=arrivals))
        print(i,fire['lost'],fire['burning'],fire['events'][-1][0]+10,len(spread),flush=True)
    data=dict(starts=starts,limits=limits,trials=trials)
    target.write_text('const splashStudy='+json.dumps(data,separators=(',',':'))+'\n')


if __name__=='__main__':
    if not __debug__:
        raise RuntimeError('Enable assertions')
    audit(*map(Path,sys.argv[1:]))
