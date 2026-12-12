"""Export terrain and pine fuel around the ridge, without save identifiers."""
import csv
import json
from pathlib import Path
import sys
import zipfile


def forest(archive):
    with zipfile.ZipFile(archive) as save:
        world=json.loads(save.read("world.json"))
    data=world['Singletons']
    size=data['MapSize']['Size']
    width,height=size['X'],size['Y']
    cells=width*height
    voxels=list(map(int,data['TerrainMap']['Voxels']['Array'].split()))
    assert width>=58 and height>=16 and len(voxels)%cells==0
    heights={}
    for y in range(16):
        for x in range(26,58):
            heights[x,y]=max((z+1 for z,v in enumerate(voxels[x+y*width::cells]) if v),default=0)
    pines={}
    for entity in world['Entities']:
        if entity['Template']!='Pine':
            continue
        c=entity['Components']
        p=c['BlockObject']['Coordinates']
        xy=p['X'],p['Y']
        if xy not in heights:
            continue
        assert xy not in pines and heights[xy]==p['Z']
        assert c['Yielder:Cuttable']['Yield']=={'Good':'Log','Amount':2}
        growth=c.get('Growable',{}).get('GrowthProgress',1)
        dead=int(c.get('LivingNaturalResource',{}).get('IsDead',False))
        assert 0<growth<=1
        pines[xy]=growth,dead
    for (x,y),h in heights.items():
        yield x-34,y-2,h,*pines.get((x,y),(0,0))


if __name__=='__main__':
    out=Path(__file__).parent
    rows=list(forest(sys.argv[1]))
    with (out/'ridge.csv').open() as f:
        ridge={(int(r['x']),int(r['y'])):float(r['growth']) for r in csv.DictReader(f)}
    assert ridge=={(x,y):g for x,y,h,g,d in rows if g and not d and 0<x<15 and 0<y<7}
    with (out/'relief.csv').open() as f:
        terrain={(int(r['x']),int(r['y'])):int(r['height']) for r in csv.DictReader(f)}
    assert terrain=={(x,y):h for x,y,h,g,d in rows if 0<=x<16 and 0<=y<8}
    with (out/'forest.csv').open('w') as f:
        writer=csv.writer(f,lineterminator='\n')
        writer.writerow(['x','y','height','growth','dead'])
        writer.writerows(rows)
