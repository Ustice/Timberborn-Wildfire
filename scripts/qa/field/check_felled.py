"""Check fire effects, native log piles and the paired standing control."""
import csv
import json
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
            if not key.startswith("Inventory:"):
                continue
            for goods in inventory.get("Storage",{}).get("Goods",[]):
                if goods["Good"]=="Log" and goods["Amount"]:
                    slot=entity["Template"],key
                    counts[slot]=counts.get(slot,0)+goods["Amount"]
    return counts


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
    assert dropped=={tile:step for tile,step in a[3].items() if tile in mature}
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
    carried=counts.pop(("LumberjackFlag.Folktails","Inventory:SimpleOutputInventory"),0)
    assert counts.pop(("Pine","Inventory:GoodStack"),0)==len(stocked)
    assert not counts and carried+len(stocked)==len(dropped)==18
    print("Dropped",len(dropped),"on site",len(stocked),"in lumberjack flag",carried)


if __name__=="__main__":
    verify(*map(Path,sys.argv[1:]))
