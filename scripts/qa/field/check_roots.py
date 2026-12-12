"""Check root events against native owners, original mortality and the replay."""
import csv
from pathlib import Path
import re
import sys

from check_forest import compare, trees


def check(original,game,study):
    compare(original,game,study)
    before=trees(original)
    living={i for i,r in before.items() if not r[1]}
    log=(game/'game.log').read_text()
    cut=set(map(int,re.findall(r'^GROVE cut (\d+)$',log,re.M)))
    killed={int(i):int(t) for t,i in re.findall(r'^GROVE death (\d+) (\d+) ',log,re.M)}
    assert killed.keys()<=living-cut
    with (game/'roots.csv').open() as f:
        changes=list(csv.DictReader(f))
    # The first measurement includes a harvested tile with no supply.
    assert [int(r['tile']) for r in changes if r['step']=='0']==sorted(living)
    for row in changes:
        step=int(row['step'])
        tile=int(row['tile'])
        assert row['alive']==row['moist']==row['soil']==str(not step and tile not in cut)
    transitions=[(int(r['step']),int(r['tile'])) for r in changes if r['step']!='0']
    assert transitions==sorted((t,i) for i,t in killed.items() if t<3200)
    assert not re.search(r'^GROVE roots .*disagreements=[1-9]',log,re.M)
    uptake=(game/'root-water').exists()
    with (game/'trees.csv').open() as f:
        at_spark={int(r['tile']):float(r['moisture']) for r in csv.DictReader(f) if r['step']=='40'}
    for i,value in at_spark.items():
        if i not in living:
            assert value==0
        elif uptake:
            assert value==.4
        else:
            assert .392<value<.394
    print('Checked',len(changes),'root events,',len(living-cut),'irrigated pines, uptake',uptake,
          'moisture at spark',at_spark[110])


if __name__=='__main__':
    check(*map(Path,sys.argv[1:]))
