"""Observe same-tick spatial overlap. This is not an injury model."""
import csv
from collections import defaultdict
from pathlib import Path
from statistics import median
import math
import re
import sys
from check_trace import samples


def audit(folder):
    active=defaultdict(set)
    steps=set()
    for step,tile,row in samples(folder):
        steps.add(step)
        if float(row["rate"])>0:
            active[step].add(tile)
    log=(folder/"game.log").read_text()
    drops=[int(t) for t in re.findall(r"^GROVE fallen (\d+) \d+$",log,re.M)]
    with (folder/"traffic.csv").open() as f:
        rows=list(csv.DictReader(f))
    actors=defaultdict(set)
    piles={}
    flags={}
    transit=defaultdict(int)
    positions={}
    carriers=set()
    distance=defaultdict(list)
    nearby=[]
    inside=[]
    laden=[]
    visitors=set()
    for row in rows:
        step,key,logs,count=(int(row[k]) for k in ("step","beaver","logs","piles"))
        assert key not in actors[step] and 0<=logs and 0<=count<=len(drops)
        actors[step].add(key)
        assert piles.setdefault(step,count)==count
        x,y,h=(float(row[k]) for k in ("x","y","height"))
        assert all(math.isfinite(v) for v in (x,y,h))
        flag,slow=int(row["flag"]),int(row["slowed"])
        assert flags.setdefault(step,flag)==flag and flag>=0 and slow in (0,1)
        transit[step]+=logs
        if logs:
            assert slow
            carriers.add(key)
            laden.append((step,key,logs))
        # Compare consecutive flat-ground samples of the same carrier.
        # Omit pickup, unload, pauses and non-log loads.
        prior=positions.get((step-4,key))
        if prior and h==prior[2]==0 and (logs,slow)==prior[3:] and (logs or not slow):
            delta=math.hypot(x-prior[0],y-prior[1])
            if delta>0:
                distance[key,bool(logs)].append(delta)
        positions[step,key]=x,y,h,logs,slow
        if not (1<=x<15 and 1<=y<7 and abs(h)<.5):
            continue
        visitors.add(key)
        tile=int(x)+16*int(y)
        if tile in active[step]:
            inside.append((step,key,tile,logs))
        if any(abs(i%16-int(x))<=1 and abs(i//16-int(y))<=1 for i in active[step]):
            nearby.append((step,key,tile,logs))
    assert set(actors)==steps and set(drops)<=steps
    taken=0
    issued=0
    retrievals=[]
    for step in sorted(piles):
        issued+=drops.count(step)
        assert issued==piles[step]+flags[step]+transit[step], (step,issued,piles[step],flags[step],transit[step])
        change=piles.get(step-4,0)+drops.count(step)-piles[step]
        assert change>=0
        taken+=change
        if change: retrievals.append((step,change))
    print(len(rows),"samples in",len(actors),"ticks,",len(visitors),"visitors,",taken,"picked up")
    for label,data in [("carrying",laden),("adjacent or same",nearby),("same tile",inside)]:
        print(label,len(data),"observations",len(set(r[1] for r in data)),"beavers",data[:2])
    if retrievals:
        print("Pickups by solver step", retrievals)
    print("Final piles, carried, flag",piles[step],transit[step],flags[step])
    for key in sorted(carriers):
        for logs in (False,True):
            spans=distance[key,logs]
            if spans:
                print("Carrier",key,"loaded" if logs else "empty",len(spans),"median tiles per tick",round(median(spans),4))
    return visitors,inside,nearby,laden


if __name__=="__main__":
    for arg in sys.argv[1:]:
        audit(Path(arg))
