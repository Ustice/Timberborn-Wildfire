"""Check native post-harvest fuel, including dead owners and new saplings."""
from pathlib import Path
import re
import struct
import sys

from check_felled import world
from check_scars import fuel_records
from check_ground import check
from ridge import stand


def single(n):
    return struct.unpack('f',struct.pack('f',float(n)))[0]


def verify(game, reload):
    log=(reload/'game.log').read_text()
    assert 'STAND done' in log and 'Exception:' not in log
    archive=game/'aftermath.timber'
    trees=dict(stand(archive))
    cut={int(i) for i in re.findall(r'^GROVE cut (\d+)$',(game/'game.log').read_text(),re.M)}
    assert cut and cut<trees.keys()
    components={e['Id']:e['Components'] for e in world(archive)['Entities']}
    for i in cut:
        owner,dead,_,size=trees[i]
        assert dead and size==1
        assert components[owner]['Yielder:Cuttable']['Yield']=={'Good':'Log','Amount':0}
    active={i:v[:2] for i,v in trees.items() if i not in cut}
    records=fuel_records(active,archive,active)
    check(game,reload)
    stumps={int(i) for i in re.findall(r'^GROVE stump (\d+)$',log,re.M)}
    fresh={int(i):(single(size),float(value),dead=='True') for i,size,value,dead in
           re.findall(r'^GROVE fresh tile=(\d+) growth=(\S+) available=(\S+) dead=(\w+)$',log,re.M)}
    restored={int(i):(float(initial),float(left)) for i,initial,left in
              re.findall(r'^GROVE scar tile=(\d+) initial=(\S+) remaining=(\S+)$',log,re.M)}
    assert stumps==cut,(cut,stumps,{i:fresh.get(i) for i in cut})
    assert fresh.keys()==active.keys()-records.keys()
    assert restored.keys()==records.keys()
    for tile,(_,dead,_,growth) in trees.items():
        size=single(growth)
        if tile in fresh:
            assert fresh[tile]==(size,14*size,dead)
        if tile in restored:
            a,b=records[tile]
            added=0 if dead else max(0,14*size-a)
            assert restored[tile]==(a+added,b+added)
    [report]=re.findall(r'^GROVE scars restored (\d+) spent=(\S+) trees=(\d+)$',log,re.M)
    assert int(report[0])==len(records) and int(report[2])==len(active)
    assert abs(float(report[1])-sum(a-b for a,b in records.values()))<.000001
    print('Stumps',sorted(cut),'fresh trees',len(fresh),'saved scars',len(restored),'spent',report[1])


if __name__=='__main__':
    verify(*map(Path,sys.argv[1:]))
