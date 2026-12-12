"""Verify the native harvest and the subsequent fire against the cleared replay."""
import csv
from itertools import groupby
from pathlib import Path
import re
import sys

from check_felled import world, log_stock
from check_ridge import validate
from clearings import CUTS
from ridge import stand


def harvest(original, game, study):
    log=(game/'game.log').read_text()
    if (game/'plan-break').exists():
        [plan]=re.findall(r'^GROVE selected (east|north)$',log,re.M)
        assert not (game/'clearing').exists()
    else:
        plan=(game/'clearing').read_text().strip()
    cut=CUTS[plan]
    assert cut
    assert sorted(int(i) for i in re.findall(r'^GROVE cut (\d+)$',log,re.M))==sorted(cut)
    [(n,ticks)]=re.findall(r'^GROVE cleared (\d+) trees after (\d+) ticks$',log,re.M)
    assert int(n)==len(cut)
    assert log.index('GROVE cleared')<log.index('GROVE wind 0 ')
    before=world(original)
    after=world(game/'aftermath.timber')
    assert not log_stock(before)
    trees=dict(stand(original))
    by_id={e['Id']:e['Components'] for e in after['Entities']}
    for i in cut:
        identity,dead,z,size=trees[i]
        assert not dead and z==3 and size==1
        if identity in by_id:
            assert by_id[identity]['Yielder:Cuttable']['Yield']==dict(Good='Log',Amount=0)
    verify_delivery(game,after,plan,len(cut),int(ticks))
    validate(original,game,study,plan=plan,cleared=cut)


def verify_delivery(game,after,plan,count,ticks,*,lead=None,final=3200):
    assert not after['Singletons']['TreeCuttingArea']['CuttingArea']
    remaining=log_stock(after)
    delivered=remaining.pop(('LumberjackFlag.Folktails','Inventory:SimpleOutputInventory'),0)
    moving=remaining.pop('transit',0)
    assert not remaining and delivered+moving==2*count
    steps=[]
    total=0
    seen=[]
    with (game/'traffic.csv').open() as f:
        for t,group in groupby(csv.DictReader(f),lambda r:int(r['step'])):
            rows=list(group)
            steps.append(t)
            [flag]={int(r['flag']) for r in rows}
            [piles]={int(r['piles']) for r in rows}
            carried=sum(int(r['logs']) for r in rows)
            for r in rows:
                if int(r['logs']):
                    assert int(r['slowed'])==1
                    seen.append(t)
            assert total<=flag+piles+carried<=2*count
            total=flag+piles+carried
            if len(steps)>=ticks:
                assert piles==0 and total==2*count
    prep=ticks if lead is None else lead
    assert steps==list(range(-1,-prep-1,-1))+list(range(4,final+1,4))
    assert flag==delivered and carried==moving
    if count:
        assert seen and seen[0]==steps[ticks-1]
        print('Collected',plan,'in',round(ticks*.6,1),'game seconds, logs at post / in transit',delivered,moving)
    else:
        assert not seen and total==0


if __name__=='__main__':
    harvest(*map(Path,sys.argv[1:]))
