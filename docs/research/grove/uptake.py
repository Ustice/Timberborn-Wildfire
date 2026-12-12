"""Sensitivity test for mapping native moisture range to root supply."""
import csv
import io
import json
from pathlib import Path
import shutil
import sys
from outlets import basin,checked_runs,grove,run
from pond_winds import same_history

# Near left, near middle and two near left, across three response times.
plans=(0,1,6,12,13,18,24,25,30)
# Zero is the current binary rule. Higher caps attenuate marginal wetness.
caps=(0,1,2,4,8)


def history(folder,cap):
    content=io.StringIO()
    print('step,tile,alive,moist,soil,supply',file=content)
    with (folder/'strength.csv').open() as f:
        rows=csv.reader(f)
        ids=list(map(int,next(rows)))
        assert len(set(ids))==len(ids)==120
        previous={}
        for tick in range(801):
            raw=list(map(float,next(rows)))
            assert len(raw)==len(ids)
            for i,v in zip(ids,raw):
                assert 0<=v<=32
                wet=v>0
                fraction=min(1,v/cap) if cap else int(wet)
                if previous.get(i)==fraction:
                    continue
                assert tick<800
                print(tick*4,i,True,wet,wet,fraction,sep=',',file=content)
                previous[i]=fraction
        assert not any(previous.values()) and next(rows,None) is None
    return content.getvalue()


def histories(folder):
    lines=(folder/'plans.csv').read_text().splitlines()
    for i in plans:
        outlet,arrivals=lines[i].split(':')
        case=folder/f'plan{i}'
        observed=basin(case,list(map(int,arrivals.split(','))),int(outlet))
        public=json.loads((grove/'outlets-data.js').read_text().split('=',1)[1])[i]
        assert all(public[k]==v for k,v in observed.items())
        for cap in caps:
            yield i,cap,f'plan{i}-cap{cap}',history(case,cap)


def prepare(folder,burns):
    burns.mkdir(parents=True,exist_ok=False)
    for file in ('wind.csv','forest.csv'):
        shutil.copyfile(grove/file,burns/file)
    for i,cap,name,content in histories(folder):
        (burns/name).mkdir()
        (burns/name/'roots.csv').write_text(content)
        if cap==0 and i in (0,12,13):
            (burns/name/'checkpoint').touch()


def verify_tail(trial):
    for file,period in [('trees.csv',140*800),('deposits.csv',512*16)]:
        with (trial/'none'/file).open('rb') as reference,(trial/'resumed'/file).open('rb') as resumed:
            assert next(reference)==next(resumed)
            for _ in range(period):
                next(reference)
            for _ in range(period):
                assert next(reference)==next(resumed)
            assert not reference.read() and not resumed.read()
    assert (trial/'fire-3200.bin').stat().st_size==(trial/'fire-6400.bin').stat().st_size>10_000_000


def audit(folder,burns,reference,target):
    log=(burns/'resume.log').read_text()
    assert 'Exiting batchmode successfully' in log and 'Exception:' not in log
    series=list(histories(folder))
    counts=checked_runs(burns,[name for _,_,name,_ in series])
    data={i:[] for i in plans}
    for i,cap,name,content in series:
        trial=burns/name
        assert (trial/'roots.csv').read_text()==content
        if cap==0:
            same_history(trial,reference/f'plan{i}',True)
            if i in (0,12,13):
                verify_tail(trial)
                size=(trial/'fire-6400.bin').stat().st_size
                assert f'POND restored {name} {size} bytes matched' in log
        fire=run(trial,'none',0,extra=800)
        assert counts[name]==(str(fire['lost']),str(fire['burning']))
        data[i].append([fire['lost'],fire['burning']])
        if cap==caps[-1]:
            print(i,data[i],flush=True)
    target.write_text('const uptakeStudy='+json.dumps(dict(caps=caps,plans=plans,cases=data),separators=(',',':'))+'\n')


if __name__=='__main__':
    if not __debug__:
        raise RuntimeError('Enable assertions')
    {'prepare':prepare,'audit':audit}[sys.argv[1]](*map(Path,sys.argv[2:]))
