"""Measure flat empty and loaded displacements for the same water carriers."""
from collections import Counter, defaultdict
import csv
import math
from pathlib import Path
from statistics import median
import sys


def compare(path):
    prior={}
    loads=Counter()
    distance=defaultdict(list)
    with (path/"traffic.csv").open() as f:
        for row in csv.DictReader(f):
            t,key,n,slow=(int(row[k]) for k in ("step","beaver","water","slowed"))
            x,y,h=(float(row[k]) for k in ("x","y","height"))
            if n:
                assert slow and int(row["logs"])==0 and n>0
                loads[key,n]+=1
            if key in prior:
                q,a,b,z,w,s=prior[key]
                if t==q+4 and h==z and h.is_integer() and n==w and slow==s and (n or not slow):
                    length=math.hypot(x-a,y-b)
                    if length>0:
                        distance[key,h,n].append(length)
            prior[key]=t,x,y,h,n,slow
    print("Water carrier samples",loads)
    for loaded in (False,True):
        moves=[value for (key,h,n),spans in distance.items()
               if bool(n)==loaded and any(k==key for k,_ in loads) for value in spans]
        if moves:
            print("Water" if loaded else "Empty",len(moves),"movements, median",round(median(moves),5))
    for (key,h,n),samples in sorted(distance.items()):
        if not n:
            continue
        empty=distance.get((key,h,0),[])
        print("Carrier",key,"height",h,"load",n,"empty",len(empty),
              round(median(empty),5) if empty else "-", "loaded",len(samples),round(median(samples),5))


if __name__=="__main__":
    for arg in sys.argv[1:]:
        compare(Path(arg))
