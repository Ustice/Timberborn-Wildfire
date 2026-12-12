"""Extract the starting pine conditions in the two-level study, excluding the air margin."""
import csv
import json
from pathlib import Path
import sys
import zipfile


def stand(archive):
    with zipfile.ZipFile(archive) as save:
        entities=json.loads(save.read('world.json'))['Entities']
    for entity in entities:
        if entity['Template']!='Pine':
            continue
        c=entity['Components']
        pos=c['BlockObject']['Coordinates']
        x,y,z=pos['X']-34,pos['Y']-2,pos['Z']
        if 1<=x<=14 and 1<=y<=6:
            alive=not c.get('LivingNaturalResource',{}).get('IsDead',False)
            growth=c.get('Growable',{}).get('GrowthProgress',1)
            yield x+16*y,(entity['Id'],not alive,z,growth)


def export(archive,out):
    trees=dict(stand(archive))
    assert len(trees)==66 and sum(z==4 for _,_,z,_ in trees.values())==7
    with out.open('w') as f:
        w=csv.writer(f,lineterminator='\n')
        w.writerow(('stand','x','y','growth','dead'))
        for i,(_,dead,z,growth) in sorted(trees.items()):
            assert 0<growth<=1 and not dead and z in (3,4)
            w.writerow(('ridge',i%16,i//16,growth,int(dead)))


if __name__=='__main__':
    export(*map(Path,sys.argv[1:]))
