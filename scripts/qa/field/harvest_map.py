"""Export one anonymous, observed collection trip per harvest, with native route elevations."""
import csv
import json
import re
import sys
from pathlib import Path
from check_clearing import harvest
from check_felled import world


def route(game):
    log=(game/'game.log').read_text()
    [prep]=map(int,re.findall(r'^GROVE cleared 1 trees after (\d+) ticks$',log,re.M))
    [cut]=map(int,re.findall(r'^GROVE cut (\d+)$',log,re.M))
    with (game/'traffic.csv').open() as f:
        data=list(csv.DictReader(f))
    [worker]={r['beaver'] for r in data if int(r['logs'])}
    trip=[]
    for r in data:
        if r['beaver']!=worker:
            continue
        step=int(r['step'])
        t=-step if step<0 else prep+step//4
        if t<280:
            continue
        assert t==280+len(trip)
        x,y,h=(float(r[k]) for k in ('x','y','height'))
        assert -13<x<16 and 0<y<19
        assert (r['logs']=='2')==(prep<=t and r['flag']=='0')
        trip.append([round(x,3),round(y,3),round(h,3)])
        if r['flag']=='2':
            break
    assert t>prep and r['flag']=='2'
    lost=len(re.findall(r'^GROVE death ',log,re.M))
    return dict(prep=prep,cut=cut,trip=trip,lost=lost)


def export(original,study,east,north,out):
    for game in (east,north):
        harvest(original,game,study)
    runs=[route(east),route(north)]
    w=world(original)['Singletons']
    voxels=list(map(int,w['TerrainMap']['Voxels']['Array'].split()))
    width=w['MapSize']['Size']['X']
    n=width*w['MapSize']['Size']['Y']
    heights=[]
    for y in range(19):
        for x in range(-13,16):
            col=voxels[x+34+(y+2)*width::n]
            heights.append(max((i+1 for i,v in enumerate(col) if v),default=0))
    assert [run['cut'] for run in runs]==[23,38]
    print([(r['prep'],len(r['trip'])+279,r['lost']) for r in runs])
    out.write_text('const harvestData = '+json.dumps(dict(heights=heights,runs=runs),separators=(',',':'))+'\n')


if __name__=='__main__':
    export(*map(Path,sys.argv[1:]))
