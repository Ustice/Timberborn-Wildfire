"""Validate a split native 140-pine run against an uninterrupted run and the editor."""
import base64
import csv
from hashlib import sha256
from pathlib import Path
import re
import struct
import sys
from uuid import UUID
from check_felled import world
from check_forest import compare, trees
from check_ground import check
from check_scars import fuel_records
from check_stumps import single
from check_stumps import single


def state(archive):
    return world(archive)['Singletons']['WildfireGroveResearch']


def incident(before,save):
    path=save/'incident.timber'
    live=trees(path)
    data=state(path)
    assert data.keys()=={'LivingWindV1'}
    raw=base64.b64decode(data['LivingWindV1'],validate=True)
    assert struct.unpack_from('<ii',raw)==(-1,400)
    assert raw[8:40]==sha256((save/'wind.csv').read_bytes()).digest()
    prior=40+512*16
    pos=prior+512
    assert struct.unpack_from('<iiHHB',raw,pos)==(0x08465247,1408,32,16,3)
    pos+=13
    [elevations]=re.findall(r'^GROVE heights ([0-9,]+)$',(save/'game.log').read_text(),re.M)
    assert raw[pos:pos+512]==bytes(map(int,elevations.split(',')))
    pos+=512
    with (save/'trees.csv').open() as f:
        latest={int(r['tile']):r for r in csv.DictReader(f) if r['step']=='1408'}
    assert latest.keys()==before.keys()
    killed=set()
    burning=0
    for i in range(512):
        guid=UUID(bytes_le=raw[40+16*i:56+16*i])
        dose,present=struct.unpack_from('<fB',raw,pos)
        pos+=5
        if i not in before:
            assert not guid.int and not raw[prior+i] and not present
            continue
        assert present==1 and before[i][0]==str(guid)==live[i][0]
        assert raw[prior+i]==int(before[i][1])
        left,heat,moisture,rate,initial=struct.unpack_from('<5d',raw,pos)
        pos+=40
        assert 0<=left<=initial==before[i][3]*14
        assert live[i][1]==(before[i][1] or left==0)
        if left==0:
            killed.add(i)
        burning+=rate>0
        row=latest[i]
        assert [heat,moisture,rate,initial-left]==[float(row[k]) for k in ('heat','moisture','rate','spent')]
        assert dose==single(row['next_dose'])
    cells=128*60*64
    assert len(raw)-pos==cells*28+512*4+128*64*16
    sources=struct.unpack_from('<512f',raw,pos+cells*24)
    assert sources==tuple(float(i==110) for i in range(512))
    assert len(killed)==burning==20
    print(len(raw),'bytes, 20 earlier deaths,',len(killed),'new deaths,',burning,'burning')
    return killed


def verify(original,control,save,resume,study,reload=None):
    compare(original,control,study)
    before=trees(original)
    dead=incident(before,save)
    a,b,c=[(folder/'game.log').read_text() for folder in (save,resume,control)]
    assert 'GROVE incident captured in Save at 1408' in a and 'GROVE incident resumed at 1408' in b
    assert 'GROVE bound 140 original pines, 20 previously exhausted' in b
    assert 'GROVE outcome intact=90 scorched=2 exhausted=48 deaths=28 alreadyDead=20' in b
    for log,start,end in ((a,0,1408),(b,1408,3200)):
        assert 'Exception:' not in log and 'Shader error' not in log and 'STAND done' in log
        for prefix in ('GROVE wind ','STAND data False '):
            def rows(text):
                return [s.split()[:8] for s in text.splitlines() if s.startswith(prefix)]
            assert len(rows(log))==(end-start)//4 and rows(log)==rows(c)[start//4:end//4]
        for prefix in ('GROVE heights ','GROVE ignition tile '):
            assert [s for s in log.splitlines() if s.startswith(prefix)]==[s for s in c.splitlines() if s.startswith(prefix)]
    def losses(text):
        return re.findall(r'^GROVE death (\d+) (\d+) ',text,re.M)
    assert losses(a)+losses(b)==losses(c) and {int(i) for t,i in losses(a)}==dead
    for name in ('trees.csv','deposits.csv'):
        left=(save/name).read_bytes()
        header,_,right=(resume/name).read_bytes().partition(b'\n')
        assert left.startswith(header+b'\n') and left+right==(control/name).read_bytes(),name
    check(resume)
    ref=control/'aftermath.timber'
    actual=resume/'aftermath.timber'
    assert state(ref)==state(actual)
    old,new=trees(ref),trees(actual)
    # Native regrowth can replace a dead original between fire ticks. Only
    # allow it for an exhausted owner absent from the entire registry.
    replaced={i for i in before if old[i][0]!=new[i][0]}
    assert replaced<={int(i) for _,i in losses(c)}
    assert all(old[i][:2]==new[i][:2] for i in before.keys()-replaced)
    ids={e['Id'] for e in world(actual)['Entities']}
    for i in replaced:
        assert old[i][0]==before[i][0] and old[i][1] and old[i][0] not in ids
        assert not new[i][1] and 0<=new[i][3]<1
    if replaced:
        scars=fuel_records({i:v[:2] for i,v in before.items()},actual,
                           {i:v[:2] for i,v in new.items()},prior={i for i,v in before.items() if v[1]},replaced=replaced)
        assert all(scars[i][1]==0 for i in replaced)
        print('New saplings in place of exhausted owners',sorted(replaced))
    if reload:
        check(resume,reload)
        report=(reload/'game.log').read_text()
        fresh={int(i):(single(size),float(value),dead=='True') for i,size,value,dead in
               re.findall(r'^GROVE fresh tile=(\d+) growth=(\S+) available=(\S+) dead=(\w+)$',report,re.M)}
        if replaced:
            assert f'GROVE retired {len(replaced)} absent exhausted owners' in report
            assert f'GROVE scars restored {len(scars)-len(replaced)} ' in report
        for i in replaced:
            assert fresh[i]==(new[i][3],14*new[i][3],False)
            assert f'GROVE scar tile={i} ' not in report
        print('Reload kept fresh fuel on',len(replaced),'replacement pines')
    print('Both halves match all 800 exchanges, deaths, original scar records and ground deposits')


if __name__=='__main__':
    verify(*map(Path,sys.argv[1:]))
