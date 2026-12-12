"""Publish aggregate salvage and in-grove locations without actor identifiers."""
import csv
import json
from pathlib import Path
import sys
from check_felled import verify
from check_traffic import audit
from check_window import board


def changes(folder):
    with (folder/"traffic.csv").open() as f:
        frames={}
        for row in csv.DictReader(f):
            tick=int(row["step"])//4
            piles,flag,logs=(int(row[k]) for k in ("piles","flag","logs"))
            sample=frames.setdefault(tick,[piles,0,flag,[]])
            sample[1]+=logs
            x,y,h=(float(row[k]) for k in ("x","y","height"))
            if 1<=x<15 and 1<=y<7 and abs(h)<.5:
                sample[3].append(int(x)+16*int(y))
    assert set(frames)==set(range(1,801))
    result=[]
    previous=[0,0,0,[]]
    for tick,current in sorted(frames.items()):
        if current!=previous:
            result.append([tick,*current])
        previous=current
    return result


def compare(original,control,immediate,delayed):
    assert not (immediate/"cool-salvage").exists() and (delayed/"cool-salvage").exists()
    assert not audit(control)[0]
    for folder in (immediate,delayed):
        verify(original,control,folder)
        assert (folder/"trees.csv").read_bytes()==(control/"trees.csv").read_bytes()
    _,_,near,_=audit(immediate)
    _,_,late,_=audit(delayed)
    assert near and not late
    data=dict(early=changes(immediate),late=changes(delayed),encounters=[s//4 for s,_,_,_ in near])
    (board/"salvage-data.js").write_text("const salvage = "+json.dumps(data,separators=(',',':'))+"\n")


if __name__=="__main__":
    compare(*map(Path,sys.argv[1:]))
