"""Match two elevations in both saves and verify each solver exchange."""
import csv
from pathlib import Path
import re
import struct
import sys

from check_aftermath import compare
from check_scars import fuel_records
from check_trace import samples
from ridge import stand


def validate(original, game, study):
    before=dict(stand(original))
    archive=game/'aftermath.timber'
    after=dict(stand(archive))
    log=(game/'game.log').read_text()
    assert 'STAND done' in log and 'Exception:' not in log and 'Shader error' not in log
    [seed]=re.findall(r'^GROVE ignition tile (\d+)$',log,re.M)
    assert seed in ('101','21','22')
    replay=study/f'ridge-{seed}'
    [row]=re.findall(r'^GROVE heights ([0-9,]+)$',log,re.M)
    heights=list(map(int,row.split(',')))
    with (study/'relief.csv').open() as f:
        assert heights==[int(r['height']) for r in csv.DictReader(f)]
    for i,(_,dead,z,growth) in before.items():
        assert heights[i]==after[i][2]==z and not dead
    cohort={i:v[:2] for i,v in before.items()}
    final={i:v[:2] for i,v in after.items()}
    compare(cohort,final,log,final_step=3200,expected=66)
    scars=fuel_records(cohort,archive,final)
    for i,(initial,_) in scars.items():
        growth=struct.unpack('f',struct.pack('f',before[i][3]))[0]
        assert initial==14*growth
    latest={}
    for step,i,r in samples(game,count=66):
        assert i in before and float(r['water'])==0
        latest[i]=float(r['spent'])
    assert step==3200 and latest.keys()==before.keys()
    assert {i:v for i,v in latest.items() if v}=={i:a-b for i,(a,b) in scars.items()}
    for file in ('trees.csv','deposits.csv'):
        assert (game/file).read_bytes()==(replay/file).read_bytes(),file
    print('Matched 52,800 tree readings, 2,048 ash pairs and',len(scars),'scars.')
    print('Exhausted at elevation 4',sorted(i for i in before if heights[i]==4 and final[i][1]))


if __name__=='__main__':
    validate(*map(Path,sys.argv[1:]))
