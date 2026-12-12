"""Check host soil flags, weighted emissions, water contact and ash transport."""

import csv
import re
import sys
import struct
from pathlib import Path
from check_trace import samples
from check_aftermath import pines
from check_ground import check as ground


def mortality(before, path):
    log=(path/'game.log').read_text()
    after=pines(path/'aftermath.timber')
    assert before.keys()<=after.keys()
    assert all(not dead and after[i][0]==key for i,(key,dead) in before.items())
    host={int(i):int(s) for s,i in re.findall(r'^GROVE host-death (\d+) (\d+)$',log,re.M)}
    fire={int(i):int(s) for s,i in re.findall(r'^GROVE death (\d+) (\d+) ',log,re.M)}
    assert not (host.keys()&fire.keys())
    dead={i for i in before if after[i][1]}
    assert dead==host.keys()|fire.keys()
    [(spent,requested,prior)]=re.findall(r'exhausted=(\d+) deaths=(\d+) alreadyDead=(\d+)',log)
    assert len(fire)==int(requested) and int(spent)==len(fire)+int(prior)
    assert int(prior)<=len(host)
    print('Saved deaths:',len(dead),'host first:',len(host),'fire first:',len(fire),
          'exhausted after native death:',prior)
    ground(path)
    return host,fire


def observations(path):
    log=(path/'game.log').read_text()
    assert 'STAND done' in log and 'Exception:' not in log and 'Shader error' not in log
    assert 'GROVE tank' not in log and 'GROVE crew' not in log
    assert 'GROVE contaminated soil under 0 pines' in log
    flags=re.findall(r'^GROVE sources (\d+) ([01]{128})$',log,re.M)
    assert flags and flags[0]==('0','0'*128)
    changes={int(s):{i for i,c in enumerate(mask) if c=='1'} for s,mask in flags}
    assert list(changes)==sorted(changes) and len(changes)==len(flags)
    assert all(s%4==0 and 0<=s<3200 for s in changes)
    kind=(path/'soil-pool').read_text().strip()
    assert kind in ('badwater','clean')
    pool={int(s):(float(depth),float(c)) for s,depth,c in
          re.findall(r'^GROVE pool (\d+) (\S+) (\S+)$',log,re.M)}
    assert list(pool)==list(range(0,3200,40))
    previous={}
    tagged=0
    totals={}
    wet=[]
    for step,i,row in samples(path):
        if step-4 in changes:
            mask=changes[step-4]
        spent=float(row['spent'])
        if i in mask:
            tagged+=spent-previous.get(i,0)
        previous[i]=spent
        depth=float(row['water'])
        if depth:
            assert i==103
            wet.append(step)
        if i==103 and step-4 in pool:
            native,c=pool[step-4]
            assert struct.pack('<f',depth)==struct.pack('<f',native)
            assert c==(1 if depth and kind=='badwater' else 0)
        if step%40==0:
            totals[step//4]=tagged
    assert len(totals)==80 and len(previous)==59 and wet
    all_sites=set().union(*changes.values())
    assert all_sites<=previous.keys()
    if kind=='clean':
        assert tagged==0 and not all_sites
    else:
        assert tagged>0 and all_sites
    print(kind, len(wet),'wet ticks,',len(all_sites),'root sites ever flagged,',
          len(flags),'states,',tagged,'tagged of',sum(previous.values()),'emitted')
    return flags,totals


def audit(path,replay):
    flags,totals=observations(path)
    assert (replay/'sources.csv').read_text().splitlines()==[s+','+mask for s,mask in flags]
    assert (replay/'trees.csv').read_bytes()==(path/'trees.csv').read_bytes()
    assert (replay/'run.log').read_text().count('TRACE 47200 native tree samples matched')==2
    with (replay/'ash.csv').open() as file:
        history=[r for r in csv.DictReader(file) if r['case']=='soil']
    assert len(history)==len(totals)
    for r in history:
        assert abs(totals[int(r['tick'])]-float(r['tagged_fuel']))<1e-8
    with (path/'deposits.csv').open() as file:
        actual=list(csv.DictReader(file))
    with (replay/'deposits.csv').open() as file:
        data=list(csv.DictReader(file))
    assert len(actual)==2048 and len(data)==4096
    worst=0.
    for i,(r,ref,zero) in enumerate(zip(actual,data[:2048],data[2048:])):
        assert ref['case']=='soil' and zero['case']=='clean'
        assert float(zero['tagged'])==0 and ref['ash']==zero['ash']
        for k,n in zip(('tick','x','y'),((i//128+1)*50,i%16,(i//16)%8)):
            assert int(r[k])==int(ref[k])==int(zero[k])==n
        for k in ('ash','tagged'):
            error=abs(float(r[k])-float(ref[k]))
            assert error<1e-6
            worst=max(worst,error)
    print('Matches',len(actual),'maximum error',worst,'settled','ash',history[-1]['ash'],'tag',history[-1]['tagged_ash'])


if __name__=='__main__':
    if len(sys.argv)==4:
        before=pines(Path(sys.argv[1]),original=True)
        for folder in sys.argv[2:]:
            observations(Path(folder))
            mortality(before,Path(folder))
    elif len(sys.argv)==2:
        observations(Path(sys.argv[1]))
    else:
        audit(*map(Path,sys.argv[1:]))
