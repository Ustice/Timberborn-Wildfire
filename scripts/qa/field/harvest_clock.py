"""Export a native work order and the first two minutes of local fire."""
import csv
import json
from pathlib import Path
import re
import sys
from check_forest import compare
from check_felled import world


def exchange(folder, tile):
    with (folder/'trees.csv').open() as f:
        return [(int(r['step']),float(r['heat']),float(r['spent'])) for r in csv.DictReader(f) if int(r['tile'])==tile]


def trip(folder):
    with (folder/'traffic.csv').open() as f:
        data=list(csv.DictReader(f))
    [worker]={r['beaver'] for r in data if int(r['logs'])}
    track=[]
    for r in data:
        if r['beaver']!=worker:
            continue
        step=int(r['step'])
        if step<0 and step!=-225:
            continue
        assert step==(-225 if not track else 4*len(track))
        x,y=map(float,(r['x'],r['y']))
        assert -6<x<18 and 1<y<24
        track.append([round(x,3),round(y,3),int(r['logs']),int(r['flag'])])
        if r['flag']=='2':
            break
    assert track[-1][3]==2
    return track


def export(archive,early,late,editor,control,out):
    compare(archive,early,editor)
    compare(archive,late,control)
    assert int((early/'preparation').read_text())==135
    assert int((late/'preparation').read_text())==0
    assert 'GROVE cancelled 111 at 568' in (late/'game.log').read_text()
    branch=exchange(early,111)
    full=exchange(late,111)
    assert branch==full[:len(branch)] and len(branch)==120
    assert all(v==0 for step,h,v in full[:141])
    assert 0<full[141][-1]<.001
    trace=trip(early)
    assert next(i for i,r in enumerate(trace) if r[2])==121 and len(trace)==146
    w=world(archive)
    flag=[e['Components']['BlockObject']['Coordinates'] for e in w['Entities'] if e['Template']=='LumberjackFlag.Folktails']
    assert flag==[dict(X=25,Y=16,Z=4)]
    # The public route is relative to the simulation window. No character IDs.
    counts=[]
    for folder in [early,late]:
        log=(folder/'game.log').read_text()
        deaths=[int(x)//4 for x in re.findall(r'^GROVE death (\d+) ',log,re.M)]
        burning=[int(x) for x in re.findall(r'^STAND data False \d+ \S+ (\d+) ',log,re.M)]
        assert len(burning)==800
        counts.append(dict(deaths=deaths,burning=burning))
    assert [len(c['deaths']) for c in counts]==[1,48]
    data=dict(track=trace,heat=[round(h,6) for _,h,v in full[:141]],counts=counts)
    out.write_text('const harvestClock = '+json.dumps(data,separators=(',',':'))+'\n')


if __name__=='__main__':
    export(*map(Path,sys.argv[1:]))
