"""Separate pre-ignition drying and air history in the recorded forest."""
import csv
from collections import deque
from pathlib import Path
import sys


def outcomes(folder,plan):
    with (folder/'result.csv').open() as f:
        rows=[r for r in csv.DictReader(f) if r['plan']==plan]
    assert len(rows)==512
    cohort={i for i,r in enumerate(rows) if float(r['initial'])>0}
    with (folder/plan/'trees.csv').open() as f:
        header=next(f)
        tail=deque(f,maxlen=len(cohort))
    final=list(csv.DictReader([header,*tail]))
    assert len({r['step'] for r in final})==1
    assert {int(r['tile']) for r in final}==cohort
    active={int(r['tile']) for r in final if float(r['rate'])>0}
    lost={i for i,r in enumerate(rows) if r['exhausted']=='True' and r['dead']=='False'}
    old={i for i,r in enumerate(rows) if r['exhausted']=='True' and r['dead']=='True'}
    return lost,old,active


def start(folder,plan,wait):
    with (folder/plan/'trees.csv').open() as f:
        for row in csv.DictReader(f):
            if int(row['tile'])==110 and int(row['step'])==40+wait*4:
                assert not float(row['heat']) and not float(row['spent'])
                return float(row['moisture'])
    raise ValueError('Missing unlit pine')


def compare(windows,series,controls):
    for plan in ['none','east','north']:
        base=windows/'start-240'
        dry=controls/'DryingOnly'
        air=controls/'AirOnly'
        both=series/'wait-50'
        fresh=start(base,plan,0)
        dried=start(dry,plan,0)
        assert fresh==start(air,plan,50)>dried==start(both,plan,50)
        for file in ('trees.csv','deposits.csv'):
            assert (windows/'start-210'/plan/file).read_bytes()==(series/'wait-0'/plan/file).read_bytes()
        b,a,d,w=[outcomes(folder,plan) for folder in [base,air,dry,both]]
        assert b==a and d==w
        print(plan,'moisture at spark',fresh,dried,'fresh vs dried',[(len(x),len(y),len(z)) for x,y,z in (b,d)])
        for wait in (0,10,20,30,40,50):
            lost,old,active=outcomes(series/f'wait-{wait}',plan)
            print(' ',wait*.6,len(lost),'new,',len(old),'old,',len(active),'active')


if __name__=='__main__':
    compare(*map(Path,sys.argv[1:]))
