"""Validate an active export, its native reload, and the uninterrupted control."""
import base64
from hashlib import sha256
from decimal import Decimal
import json
from pathlib import Path
import re
import struct
import sys
from uuid import UUID
import zipfile
from check_aftermath import pines
from check_scars import fuel_records
from check_window import board, read_trial
from check_tank import stock


def snapshot(before, path, *, wet=False):
    at_save=pines(path)
    with zipfile.ZipFile(path) as archive:
        data=json.loads(archive.read("world.json"))["Singletons"]["WildfireGroveResearch"]
    if wet:
        assert set(data)=={"LivingWindV1","PaidOutletV1"}
        tank,start,delay=data["PaidOutletV1"].split(",")
        assert (start,delay)==("972","480")
        assert stock(path)[str(UUID(tank)),"Inventory:Stockpile"]==168
    else:
        assert set(data)=={"LivingWindV1"}
    raw=base64.b64decode(data["LivingWindV1"],validate=True)
    assert struct.unpack_from("<i",raw)[0]==500
    assert raw[4:36]==sha256((board/"wind.csv").read_bytes()).digest()
    pos=36+128*16
    assert struct.unpack_from("<ii",raw,pos)==(0x03465247,1012 if wet else 2000)
    pos+=8
    lost=set()
    burning=0
    for i in range(128):
        guid=UUID(bytes_le=raw[36+16*i:52+16*i])
        dose,present=struct.unpack_from("<fB",raw,pos)
        pos+=5
        assert (i in before)==(guid.int!=0) and present==int(i in before)
        if not present:
            continue
        assert before[i][0]==str(guid)==at_save[i][0]
        left,heat,moisture,rate,initial=struct.unpack_from("<5d",raw,pos)
        pos+=40
        assert 0<=left<=initial<=14 and 0<=rate<=1 and 0<=moisture<=1 and heat>=0
        assert at_save[i][1]==(left==0)
        if left==0:
            lost.add(i)
        if rate>0:
            burning+=1
    assert len(raw)-pos==64*48*32*24 and burning>0
    print(len(raw),"bytes,",len(lost),"dead,",burning,"burning")
    return lost,burning


def verify(original,control,save,reload,*,wet=False):
    before=pines(original,original=True)
    wind,reports,_,deaths,_,_=read_trial(before,control,72 if wet else 0)
    split=253 if wet else 500
    lost={i for i,t in deaths.items() if t<=split*4}
    at_save,burning=snapshot(before,save/"incident.timber",wet=wet)
    assert at_save==lost and int(reports[split-1][3])==burning
    first=(save/"game.log").read_text()
    last=(reload/"game.log").read_text()
    assert f"GROVE incident captured in Save at {split*4}" in first
    assert f"GROVE incident resumed at {split*4}" in last
    if wet:
        assert first.count("GROVE tank ")==1 and "after=168 volume=6" in first
        assert "GROVE opened " not in first and "GROVE tank " not in last
        assert "GROVE restored outlet 1452" in last
        assert re.findall(r"^GROVE opened (\d+)$",last,re.M)==["1452"]
        print("Verified a single withdrawal and the pending outlet opened at step 1452")
    assert f"GROVE bound 59 original pines, {len(lost)} previously exhausted" in last
    water_diffs=[]
    for log,start,end in ((first,0,split),(last,split,700)):
        assert "Exception:" not in log and "Shader error" not in log and "STAND done" in log
        vectors=[s.split()[2:] for s in log.splitlines() if s.startswith("GROVE wind ")]
        samples=[s.split()[3:8] for s in log.splitlines() if s.startswith("STAND data ")]
        assert vectors==wind[start:end]
        assert len(samples)==end-start
        for actual,reference in zip(samples,reports[start:end]):
            expected=reference[1:]
            assert actual[0]==expected[0] and actual[2:]==expected[2:], (actual,expected)
            if actual[1]!=expected[1]:
                assert wet and start==split
                water_diffs.append((actual[0],abs(Decimal(actual[1])-Decimal(expected[1]))))
        events=[(int(tile),int(tick)) for tick,tile in re.findall(r"^GROVE death (\d+) (\d+) ",log,re.M)]
        assert events==[(i,t) for i,t in deaths.items() if start*4<t<=end*4]
    def result(folder):
        after=folder/"aftermath.timber"
        cohort=pines(after)
        return {i:cohort[i] for i in before},fuel_records(before,after,cohort)
    assert result(reload)==result(control)
    if wet:
        assert sum(stock(reload/"aftermath.timber").values())==sum(stock(control/"aftermath.timber").values())
    print(f"Matched fire outcomes on {split} prior and {700-split} resumed ticks, every death and final scar")
    if water_diffs:
        maximum=max(delta for _,delta in water_diffs)
        print("Water depth differs on",len(water_diffs),"ticks. First step",water_diffs[0][0],
              "max summed delta",maximum,"max mean delta",maximum/5)
        # Native depths are logged to six places. Report any drift and
        # guard against regression beyond the measured wet reload envelope.
        assert maximum<=Decimal("0.000002")
    else:
        print("Every logged water sum matched exactly")


if __name__=="__main__":
    assert len(sys.argv)==5 or (len(sys.argv)==6 and sys.argv[5]=="--wet")
    verify(*map(Path,sys.argv[1:5]),wet=len(sys.argv)==6)
