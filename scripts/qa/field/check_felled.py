"""Check fire effects, native log piles and the paired standing control."""
import csv
import json
from itertools import groupby
from pathlib import Path
import re
import sys
import zipfile
from check_aftermath import pines
from check_trace import samples
from check_window import board, read_trial


def world(path):
    with zipfile.ZipFile(path) as save:
        return json.loads(save.read("world.json"))


def log_stock(snapshot):
    counts={}
    for entity in snapshot["Entities"]:
        for key,inventory in entity["Components"].items():
            if key=="GoodCarrier":
                carried=inventory["CarriedGood"]["GoodAmount"]
                if carried["Good"]=="Log":
                    counts["transit"]=counts.get("transit",0)+carried["Amount"]
            if not key.startswith("Inventory:"):
                continue
            for goods in inventory.get("Storage",{}).get("Goods",[]):
                if goods["Good"]=="Log" and goods["Amount"]:
                    slot=entity["Template"],key
                    counts[slot]=counts.get(slot,0)+goods["Amount"]
    return counts


def clearance(folder):
    quiet=spent=0
    for step,group in groupby(samples(folder),key=lambda r:r[0]):
        rows=[row for _,_,row in group]
        total=sum(float(r["spent"]) for r in rows)
        hot=any(float(r["heat"])>=.45 or float(r["rate"])>0 for r in rows)
        quiet=quiet+1 if not hot and spent==total and total else 0
        spent=total
        if quiet==20:
            return step
    raise AssertionError("Stand never cooled")


def verify(original,standing,fallen):
    cohort=pines(original,original=True)
    a=read_trial(cohort,standing,12,offset=240,tile=101)
    b=read_trial(cohort,fallen,12,offset=240,tile=101)
    assert a==b and sum(1 for _ in samples(fallen))==47200
    assert (standing/"trees.csv").read_bytes()==(fallen/"trees.csv").read_bytes()
    events=re.findall(r"^GROVE fallen (\d+) (\d+)$",(fallen/"game.log").read_text(),re.M)
    dropped={int(tile):int(step) for step,tile in events}
    with (board/"pines.csv").open() as f:
        mature={int(r["x"])+16*int(r["y"]) for r in csv.DictReader(f)
                if r["stand"]=="patch" and float(r["growth"])==1}
    assert len(events)==len(dropped)
    expected={tile:step for tile,step in a[3].items() if tile in mature}
    if (fallen/"cool-salvage").exists():
        tick=clearance(standing)
        assert tick>max(a[3].values()) and dropped==dict.fromkeys(expected,tick)
        print("Cleared after cooling at",tick*.15,"seconds")
    else:
        assert dropped==expected
    after=world(fallen/"aftermath.timber")
    assert not after["Singletons"]["TreeCuttingArea"]["CuttingArea"]
    entities={e["Id"]:e["Components"] for e in after["Entities"]}
    stocked=set()
    for tile,(identity,_) in cohort.items():
        tree=entities[identity]
        if tile in dropped:
            assert tree["Yielder:Cuttable"]["Yield"]=={"Good":"Log","Amount":0}
        pile=tree.get("Inventory:GoodStack",{}).get("Storage",{}).get("Goods",[])
        if pile:
            assert pile==[{"Good":"Log","Amount":1}]
            stocked.add(tile)
    assert not log_stock(world(original))
    assert not log_stock(world(standing/"aftermath.timber"))
    assert stocked<=dropped.keys()
    counts=log_stock(after)
    transit=counts.pop("transit",0)
    flag=counts.pop(("LumberjackFlag.Folktails","Inventory:SimpleOutputInventory"),0)
    assert counts.pop(("Pine","Inventory:GoodStack"),0)==len(stocked)
    assert not counts and flag+transit+len(stocked)==len(dropped)==18
    print("Dropped",len(dropped),"on site",len(stocked),"in transit",transit,"in lumberjack flag",flag)


if __name__=="__main__":
    verify(*map(Path,sys.argv[1:]))
