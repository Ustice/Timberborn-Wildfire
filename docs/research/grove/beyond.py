"""Check the seven domains and export the same world locations for the board."""
import csv
import itertools
import json
from pathlib import Path
import sys

HERE=Path(__file__).parent
SCENES=['Ridge','Extend','Terrain','Border','Forest','Far','Full']
PLANS=['none','east','north','upper']


def case(rows):
    tiles={}
    for r in rows:
        xy=int(r['x']),int(r['y'])
        assert xy not in tiles
        a,b=int(r['first']),int(r['last'])
        initial=float(r['initial'])
        spent=float(r['spent'])
        assert 0<=spent<=initial<=14
        assert 0<=float(r['tagged'])<=float(r['ash'])+.00001
        assert (a==b==0 and spent==0) or (0<a<=b<3200 and spent>0)
        assert (r['exhausted']=='True')==(spent>0 and spent==initial)
        if initial:
            tiles[xy]=[int(r['dead']=='True'),a,b,int(r['exhausted']=='True')]
        else:
            tiles[xy]=None
    return tiles


def lost(tiles):
    return {xy for xy,tree in tiles.items() if tree and tree[3]}


def core(tiles):
    return {p for p in tiles if 0<p[0]<15 and 0<p[1]<7}


def export(source):
    with (source/'result.csv').open() as f:
        runs={k:case(rows) for k,rows in itertools.groupby(csv.DictReader(f),lambda r:(r['scene'],r['plan']))}
    assert list(runs)==list(itertools.product(SCENES,PLANS))
    with (HERE/'forest.csv').open() as f:
        floors={(int(r['x']),int(r['y'])):int(r['height']) for r in csv.DictReader(f)}
    out={'heights':list(floors.values()),'scenes':[],'runs':{}}
    for scene,n in zip(SCENES,[66,66,66,90,124,124,140]):
        totals=[]
        for plan in PLANS:
            original=runs['Ridge',plan]
            tiles=runs[scene,plan]
            assert sum(bool(v) for v in tiles.values())==n-int(plan in ('east','north'))
            assert core(lost(tiles))==lost(original)
            assert all(not tiles[p][0] for p in lost(tiles))
            totals.append(len(lost(tiles)))
            if scene in ('Ridge','Full'):
                out['runs'][scene+plan]=[[i,*tiles[p]] for i,p in enumerate(floors) if tiles.get(p)]
        print(scene,n,totals)
        out['scenes'].append([scene,n,*totals])
    a,b=runs['Ridge','none'],runs['Full','none']
    t,p=max((a[p][1]-b[p][1],p) for p in lost(a))
    print('Most advanced first fuel loss',p,t*.15,a[p][1]*.15,b[p][1]*.15)
    assert (t,p)==(560,(10,2)) and a[p][1]==1694
    (HERE/'beyond-data.js').write_text('const beyondData = '+json.dumps(out,separators=(',',':'))+'\n')


if __name__=='__main__':
    export(Path(sys.argv[1]))
