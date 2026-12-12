"""Summarize the terrain and omitted fuel under the fixed 16 x 8 research volume."""

from collections import Counter
import csv
import json
from pathlib import Path
import sys
import zipfile


def read(archive):
    with zipfile.ZipFile(archive) as save:
        world=json.loads(save.read("world.json"))
    size=world["Singletons"]["MapSize"]["Size"]
    width,height=size["X"],size["Y"]
    cells=width*height
    v=list(map(int,world["Singletons"]["TerrainMap"]["Voxels"]["Array"].split()))
    assert len(v)%cells==0 and set(v)=={0,1}
    tops=[max((z+1 for z,solid in enumerate(v[i::cells]) if solid),default=0) for i in range(cells)]
    trees={}
    for e in world["Entities"]:
        c=e["Components"]
        if "Yielder:Cuttable" not in c:
            continue
        pos=c["BlockObject"]["Coordinates"]
        x,y,z=pos["X"],pos["Y"],pos["Z"]
        assert tops[x+y*width]==z
        if not (34<=x<50 and 2<=y<10):
            continue
        i=x-34+(y-2)*16
        assert i not in trees
        trees[i]=e["Template"]
    for i in range(128):
        x,y=i%16,i//16
        z=tops[34+x+(y+2)*width]
        name=trees.get(i,"")
        active=1<=x<=14 and 1<=y<=6 and z==3 and name=="Pine"
        yield (x,y,z,name,int(active))


def main(archive,*runs):
    rows=list(read(archive))
    with Path(__file__).with_name('pines.csv').open() as f:
        expected={(int(r['x']),int(r['y'])) for r in csv.DictReader(f) if r['stand']=='patch'}
    assert {(x,y) for x,y,z,name,active in rows if active}==expected
    print('Surface elevations',Counter(r[2] for r in rows))
    print('Excluded trees',Counter(r[3] for r in rows if r[3] and not r[4]))
    for run in runs:
        with (run/'deposits.csv').open() as f:
            final=list(csv.DictReader(f))[-128:]
        assert len(final)==128
        by_height=Counter()
        for r,(x,y,z,_,_) in zip(final,rows):
            assert (int(r['x']),int(r['y']))==(x,y)
            by_height[z]+=float(r['ash'])
        mass=sum(by_height.values())
        print(run.name,by_height,'off plane',100*(1-by_height[3]/mass),'%')
    with Path(__file__).with_name('relief.csv').open('w') as f:
        writer=csv.writer(f,lineterminator='\n')
        writer.writerow(['x','y','height','tree','included'])
        writer.writerows(rows)


if __name__=='__main__':
    main(*map(Path,sys.argv[1:]))
