"""Connect native walker arrivals, water and roots to the Metal forest replay."""
from collections import defaultdict
import csv
import json
from pathlib import Path
import re
import shutil
import sys

qa=Path(__file__).resolve().parents[1]
grove=qa.parents[1]/'docs/research/grove'
sys.path[:0]=[str(grove),str(qa/'native')]
from burn import run
from course import audit_courses

starts=(11,61,111)
limits=(1,2,3,5,10,30)
methods=('bucket0','bucket1')


def routes(native):
    times,_=audit_courses(native)
    with Path(__file__).with_name('crew.csv').open() as f:
        assert list(csv.reader(f))==[['23',key,*map(str,times[23][key])] for key in methods]
    return times[23]


def plans(arrivals):
    return [(start,limit,method,[start+t for t in arrivals[method][:limit]])
            for start in starts for limit in limits for method in methods]


def prepare(native,output):
    series=plans(routes(native))
    output.mkdir(parents=True,exist_ok=False)
    shutil.copyfile(native/'arrivals.csv',output/'arrivals.csv')
    for file in ['forest.csv','wind.csv']:
        shutil.copyfile(grove/file,output/file)
    with (output/'plans.csv').open('x') as f:
        for *_,ticks in series:
            print(*ticks,sep=',',file=f)


def irrigation(folder,arrivals):
    with (folder/'roots.csv').open() as file:
        changes=defaultdict(dict)
        for row in csv.DictReader(file):
            assert row['alive']=='True' and row['moist']==row['soil']
            step,i=int(row['step']),int(row['tile'])
            assert step%4==0 and 0<=step<3200 and i not in changes[step//4]
            changes[step//4][i]=row['moist']=='True'
    assert len(changes[0])==120 and not any(changes[0].values())
    state={}
    levels=[]
    events=[]
    with (folder/'pond.csv').open() as file:
        rows=csv.reader(file)
        next(rows)
        for tick in range(801):
            t,water,moist,*cells=next(rows)
            water=float(water)
            assert int(t)==tick and len(cells)==6
            assert all(0<=float(cell)<2 for cell in cells) and abs(sum(map(float,cells))-water)<1e-6
            spent=sum(a<tick for a in arrivals)
            assert 0<=water<=spent*.2+1e-5
            if tick:
                loss=levels[-1]+arrivals.count(tick-1)*.2-water
                assert -1e-5<=loss<.01, (folder,tick,loss)
            for i,wet in changes[tick].items():
                if tick:
                    assert state[i]!=wet
                    # This snapshot is consumed on the next exchange.
                    events.append([tick+1,i,int(wet)])
                state[i]=wet
            if tick<800:
                assert sum(state.values())==int(moist)
            levels.append(water)
        assert next(rows,None) is None
    return levels,events


def controls(game,editor,levels,events):
    # The two real launches retain only living roots. Their smoke and
    # combustion outputs must match even after a death removes a root.
    for name in ('trees.csv','deposits.csv'):
        assert (game/name).read_bytes()==(editor/'none'/name).read_bytes()
    log=(game/'game.log').read_text()
    measured={int(t)//4:float(level) for t,level in re.findall(r'^GROVE irrigation (\d+) (.+)$',log,re.M)}
    assert len(measured)==81 and measured[0]==0
    diff=[abs(levels[i]-v) for i,v in measured.items()]
    assert max(diff)<1e-5
    with (game/'roots.csv').open() as file:
        active=[[int(r['step'])//4+1,int(r['tile']),int(r['moist']=='True')] for r in csv.DictReader(file)
                if r['step']!='0' and r['alive']=='True']
    assert events==active
    print(editor.name,'matches the game,',sum(v==0 for v in diff),'exact volume samples of',len(diff),'max error',max(diff))


def extension(case,longer,history):
    for file in ('roots.csv','pond.csv'):
        assert (case/file).read_bytes()==(longer/file).read_bytes()
    for file in ('trees.csv','deposits.csv'):
        assert (longer/'none'/file).read_bytes().startswith((case/'none'/file).read_bytes())
    fire=run(longer,'none',0,extra=800)
    assert [e for e in fire['events'] if e[0]<=790]==history['events']
    assert not fire['burning']
    return fire


def audit(native,folder,filled,held,follow,target):
    times=routes(native)
    extra=(follow/'run.log').read_text()
    assert 'Exiting batchmode successfully' in extra and 'Exception:' not in extra
    for file in ('forest.csv','wind.csv'):
        assert (follow/file).read_bytes()==(grove/file).read_bytes()
    for file in ('forest.csv','wind.csv'):
        assert (grove/file).read_bytes()==(folder/file).read_bytes()
    assert (native/'arrivals.csv').read_bytes()==(folder/'arrivals.csv').read_bytes()
    series=plans(times)
    with (folder/'plans.csv').open() as file:
        assert [list(map(int,row)) for row in csv.reader(file)]==[ticks for *_,ticks in series]
    log=(folder/'run.log').read_text()
    assert 'Exiting batchmode successfully' in log and 'Exception:' not in log and 'error CS' not in log
    names=re.findall(r'^POND (\w+)$',log,re.M)
    counts=re.findall(r'^FOREST Full none trees 140 exhausted \d+ core \d+ killed (\d+) active (\d+)',log,re.M)
    trials=dict(times,dry=[],instant=[0]*30,single=[16],steady=times['bucket1'])
    trials.update({f'plan{i}':ticks for i,(*_,ticks) in enumerate(series)})
    assert sorted(trials)==names and len(names)==len(counts)
    public={}
    for name,(lost,burning) in zip(names,counts):
        case=folder/name
        levels,events=irrigation(case,trials[name])
        fire=run(case,'none',0)
        assert fire['lost']==int(lost) and fire['burning']==int(burning)
        if name in ('dry','instant'):
            controls(filled if name=='instant' else held,case,levels,events)
        if fire['burning']:
            original={'plan1':'plan0','plan13':'plan12'}.get(name,name)
            longer=extension(case,follow/original,fire)
            fire.update(continued=longer['lost'],later=[r for r in longer['events'] if r[0]>790])
            print(name,'continued',longer['lost'])
        if name.startswith('plan') or name in ('dry','instant'):
            end=max((i for i,v in enumerate(levels) if v>0),default=0)
            public[name]=dict(arrivals=trials[name],roots=events,lastWater=end,**fire)
    for left,right in [('steady','bucket1'),('plan0','plan1'),('plan12','plan13'),('plan24','plan25')]:
        for file in ('roots.csv','pond.csv','none/trees.csv','none/deposits.csv','result.csv'):
            assert (folder/left/file).read_bytes()==(folder/right/file).read_bytes()
    for i,(start,limit,method,_) in enumerate(series):
        f=public[f'plan{i}']
        print(start,limit,method,f['lost'],f['burning'])
    target.write_text('const deliveryStudy='+json.dumps(dict(starts=starts,limits=limits,cases=public),separators=(',',':'))+'\n')


if __name__=='__main__':
    if not __debug__:
        raise RuntimeError('Enable assertions')
    {'prepare':prepare,'audit':audit}[sys.argv[1]](*map(Path,sys.argv[2:]))
