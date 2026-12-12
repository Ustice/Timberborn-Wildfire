"""Compare both water budgets with native dry-state transitions and an independent fire run."""
import csv
from pathlib import Path
import re
import sys

from check_forest import compare, trees
from check_felled import world


def tank(path):
    tanks=[e for e in world(path)['Entities'] if e['Template']=='MediumTank.Folktails'
           and e['Components']['BlockObject']['Coordinates']==dict(X=25,Y=18,Z=4)]
    [source]=tanks
    contents=source['Components']['Inventory:Stockpile']['Storage']['Goods']
    return next(g['Amount'] for g in contents if g['Good']=='Water')


def audit(original,game,study):
    compare(original,game,study)
    log=(game/'game.log').read_text()
    planned=(game/'plan-pond').exists()
    assert (game/'root-water').exists() and (planned or (game/'irrigation').exists())
    [receipt]=re.findall(r'^GROVE tank stock=(\d+) free=(\d+) floor=(\d+) after=(\d+) volume=(\d+)$',log,re.M)
    start,free,floor,after,volume=map(int,receipt)
    if planned:
        [choice]=re.findall(r'^GROVE selected (fill|hold)$',log,re.M)
        assert floor==dict(fill=120,hold=160)[choice]
    else:
        assert floor==int((game/'tank-reserve').read_text())
    assert start==tank(original)
    assert volume==(6 if free-30>=floor else 0) and start-after==volume*5
    samples=[(int(t),float(d)) for t,d in re.findall(r'^GROVE irrigation (\d+) (\S+)$',log,re.M)]
    assert [t for t,_ in samples]==[0,4,*range(40,3200,40)]
    assert all(0<=v<=volume+.0001 for t,v in samples)
    original_trees=trees(original)
    living={i for i,v in original_trees.items() if not v[1]}
    deaths=[(int(t),int(i)) for t,i in re.findall(r'^GROVE death (\d+) (\d+) ',log,re.M)]
    with (game/'roots.csv').open() as f:
        changes=list(csv.DictReader(f))
    assert [int(r['tile']) for r in changes if r['step']=='0']==sorted(living)
    assert all(r['moist']==r['soil']=='False' for r in changes if r['step']=='0')
    dead=[(int(r['step']),int(r['tile'])) for r in changes if r['alive']=='False']
    assert dead==[(t,i) for t,i in deaths if t<3200]
    assert len(set(i for t,i in deaths))==len(deaths)
    hydrated={int(r['tile']) for r in changes if r['moist']=='True'}
    assert hydrated<=living
    mismatches=[r for r in changes if r['moist']!=r['soil']]
    print('Water',start,'→',after,'at release, final',tank(game/'aftermath.timber'))
    print('Pond volume first and last',samples[1],samples[-1])
    print(len(hydrated),'reached by roots,',len(deaths),'fire deaths,',len(mismatches),'flag transitions out of sync')


if __name__=='__main__':
    audit(*map(Path,sys.argv[1:]))
