"""Check a cold-process continuation of the late northern harvest."""
import csv
from pathlib import Path
import re
import sys

from check_felled import world, log_stock
from check_forest import compare, trees
from check_scars import fuel_records


def follow(original,first,last,early,full):
    compare(original,first,early/'wait-50')
    a,b=[(folder/'game.log').read_text() for folder in (first,last)]
    assert 'GROVE selected north' in a and 'GROVE light at 240' in a
    assert 'STAND done' in b and 'Exception:' not in b and 'Shader error' not in b
    assert 'GROVE incident resumed at 3400' in b and 'GROVE confirmed harvest 142' in b
    assert 'GROVE cut ' not in b and 'GROVE marked ' not in b
    assert 'GROVE holding final recorded wind' in b
    weather=[s.split()[3:] for s in a.splitlines() if s.startswith('GROVE wind ')]
    tail=[s.split()[2:] for s in b.splitlines() if s.startswith('GROVE wind ')]
    assert len(weather)==850
    assert tail==[[str(t),*weather[-1]] for t in range(3400,6400,4)]
    for file in ('trees.csv','deposits.csv'):
        prefix=(first/file).read_bytes()
        header,_,suffix=(last/file).read_bytes().partition(b'\n')
        assert prefix.startswith(header+b'\n') and prefix+suffix==(full/'north'/file).read_bytes(),file

    before=trees(original)
    archive=last/'aftermath.timber'
    after=trees(archive)
    old=world(first/'incident.timber')
    new=world(archive)
    assert after[142][0]==before[142][0] and after[142][1] and after[142][4]==0
    assert sum(log_stock(new).values())==sum(log_stock(old).values())==2
    del before[142]
    prior={i for i,v in before.items() if v[1]}
    with (full/'result.csv').open() as f:
        rows=list(csv.DictReader(f))
    assert len(rows)==512
    exhausted={i for i,r in enumerate(rows) if r['exhausted']=='True'}
    spent={i:float(r['spent']) for i,r in enumerate(rows) if float(r['spent'])}
    events=[(int(i),int(t)) for t,i in re.findall(r'^GROVE death (\d+) (\d+) ',a+'\n'+b,re.M)]
    killed={i:((int(rows[i]['last'])+3)//4)*4 for i in exhausted-prior}
    assert len(events)==len(killed) and dict(events)==killed
    replaced={i for i in before if i not in after or after[i][0]!=before[i][0]}
    assert replaced<=exhausted
    assert {i for i in before if i in after and after[i][1]}|replaced==prior|exhausted
    owners={e['Id'] for e in new['Entities']}
    assert all(before[i][0] not in owners for i in replaced)
    scars=fuel_records({i:v[:2] for i,v in before.items()},archive,
                       {i:v[:2] for i,v in after.items()},prior=prior,replaced=replaced,spent_dead=exhausted&prior)
    assert {i:m-n for i,(m,n) in scars.items()}==spent
    print('Matched 222400 tree samples, 16384 ash pairs,',len(killed),'new deaths,',len(scars),'scars,',
          len(replaced),'replaced owners and one harvest')


if __name__=='__main__':
    follow(*map(Path,sys.argv[1:]))
