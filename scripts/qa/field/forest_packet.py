"""Read a live 32 by 16 forest packet and match its native owners and last fire exchange."""
import base64
import csv
from hashlib import sha256
import re
import struct
from uuid import UUID
from check_stumps import single


def incident(before,live,data,save,step,offset,*,cut=None):
    if cut is None:
        assert data.keys()=={'LivingWindV1'}
    else:
        assert data.keys()=={'LivingWindV1','BurnPlanV1'}
        assert data['BurnPlanV1']==f'{step-3160},{cut}'
    raw=base64.b64decode(data['LivingWindV1'],validate=True)
    assert struct.unpack_from('<ii',raw)==(-1,offset)
    assert raw[8:40]==sha256((save/'wind.csv').read_bytes()).digest()
    prior=40+512*16
    pos=prior+512
    assert struct.unpack_from('<iiHHB',raw,pos)==(0x08465247,step,32,16,3)
    pos+=13
    [elevations]=re.findall(r'^GROVE heights ([0-9,]+)$',(save/'game.log').read_text(),re.M)
    assert raw[pos:pos+512]==bytes(map(int,elevations.split(',')))
    pos+=512
    with (save/'trees.csv').open() as f:
        latest={int(r['tile']):r for r in csv.DictReader(f) if int(r['step'])==step}
    assert latest.keys()==before.keys()-{cut}
    killed=set()
    burning=0
    for i in range(512):
        guid=UUID(bytes_le=raw[40+16*i:56+16*i])
        dose,present=struct.unpack_from('<fB',raw,pos)
        pos+=5
        if i not in before:
            assert not guid.int and not raw[prior+i] and not present
            continue
        assert before[i][0]==str(guid)
        if i==cut:
            assert not present and not raw[prior+i] and not dose
            assert live[i][0]==str(guid) and live[i][1] and live[i][4]==0
            continue
        assert present==1
        assert raw[prior+i]==int(before[i][1])
        left,heat,moisture,rate,initial=struct.unpack_from('<5d',raw,pos)
        pos+=40
        assert 0<=left<=initial==before[i][3]*14
        if live[i][0]!=str(guid):
            assert cut is not None and left==0 and not live[i][1]
        else:
            assert live[i][1]==(before[i][1] or left==0)
        if left==0 and not before[i][1]:
            killed.add(i)
        burning+=rate>0
        row=latest[i]
        assert [heat,moisture,rate,initial-left]==[float(row[k]) for k in ('heat','moisture','rate','spent')]
        assert dose==single(row['next_dose'])
    cells=128*60*64
    assert len(raw)-pos==cells*28+512*4+128*64*16
    sources=struct.unpack_from('<512f',raw,pos+cells*24)
    assert sources==tuple(float(i==110) for i in range(512))
    if cut is None:
        assert len(killed)==burning==20
    else:
        assert burning>0
    print(len(raw),'bytes, 20 earlier deaths,',len(killed),'new deaths,',burning,'burning')
    return killed
