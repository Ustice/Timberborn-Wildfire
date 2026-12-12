"""Correlate native yield offers, cutting events and logs at the flag."""
import csv
import json
from pathlib import Path
import re
import sys
import zipfile
sys.path.insert(0,str(Path(__file__).resolve().parents[1]/"field"))
from check_aftermath import pines
from check_window import board


def world(path):
    with zipfile.ZipFile(path) as save:
        return json.loads(save.read("world.json"))


def flag(world):
    [post]=[e for e in world["Entities"] if e["Template"]=="LumberjackFlag.Folktails"]
    return sum(g["Amount"] for k,v in post["Components"].items() if k.startswith("Inventory:")
               for g in v.get("Storage",{}).get("Goods",[]) if g["Good"]=="Log")


def verify(original, folder, prior):
    log=(folder/"game.log").read_text()
    assert "STAND done" in log and "Exception:" not in log
    before=world(original)
    after=world(folder/"harvest.timber")
    assert flag(before)==2*len(prior)
    assert before["Singletons"]["WildfireGroveResearch"]==after["Singletons"]["WildfireGroveResearch"]
    cohort=pines(original)
    burned={i for i,(_,dead) in cohort.items() if dead}
    expected={(34+i%16,2+i//16,3) for i in burned}
    for world_state,tiles in [(before,expected if prior else set()),(after,expected)]:
        selected=world_state["Singletons"]["TreeCuttingArea"]["CuttingArea"]
        assert {(p["X"],p["Y"],p["Z"]) for p in selected}==tiles
    with (board/"pines.csv").open() as f:
        mature={int(r["x"])+16*int(r["y"]) for r in csv.DictReader(f)
                if r["stand"]=="patch" and float(r["growth"])==1}
    offers={}
    for tile,ready,amount in re.findall(r"^SALVAGE offer (\d+) yielding=(\w+) Log (\d+)$",log,re.M):
        i=int(tile)
        assert i not in offers and (ready=="True")==bool(int(amount))
        assert int(amount)==(2 if i in mature-prior else 0)
        offers[i]=int(amount)
    assert offers.keys()==burned and len(burned)==36
    print("Eligible",sum(v>0 for v in offers.values()),"of",len(burned),"dead pines")
    cuts=[int(tile) for tile in re.findall(r"^SALVAGE cut \d+ (\d+) \d+$",log,re.M)]
    [(tick,count,stock)]=re.findall(r"^SALVAGE finish (\d+) cuts=(\d+) logs=(\d+)$",log,re.M)
    assert flag(after)==int(stock) and len(cuts)==len(set(cuts))==int(count)
    print("Tick",tick,"cuts",cuts,"logs in flag",flag(after))
    assert cuts and sum(offers[i] for i in cuts)==flag(after)-flag(before)>0
    live={e["Id"]:e["Components"] for e in after["Entities"]}
    assert not prior.intersection(cuts)
    spent=prior.union(cuts)
    for i in spent:
        stump=live[cohort[i][0]]
        assert stump["LivingNaturalResource"]["IsDead"]
        assert stump["Yielder:Cuttable"]["Yield"]=={"Good":"Log","Amount":0}
    return spent


if __name__=="__main__":
    assert len(sys.argv) in (3,4)
    original=Path(sys.argv[1])
    prior=set()
    for folder in map(Path,sys.argv[2:]):
        prior=verify(original,folder,prior)
        original=folder/"harvest.timber"
