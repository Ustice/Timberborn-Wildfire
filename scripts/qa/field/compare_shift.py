"""Compare the nearest pair of recorded-wind challenges and export the two paths."""
import csv
import json
from pathlib import Path
import re
import sys
from check_shift import check
from check_trace import samples
from check_window import board


def raw(folder):
    log=(folder/"game.log").read_text()
    dead={int(i):int(t)//4 for t,i in re.findall(r"^GROVE death (\d+) (\d+) ",log,re.M)}
    rows={(step//4,tile):r for step,tile,r in samples(folder)}
    assert len(rows)==47200
    return dead,rows


def paths(dead,rows,sites):
    flames={}
    spent=[0]*801
    for (tick,tile),r in rows.items():
        if tile in sites:
            spent[tick]+=float(r["spent"])
        if float(r["rate"])>0:
            intervals=flames.setdefault(tile,[])
            if intervals and intervals[-1][1]==tick-1:
                intervals[-1][1]=tick
            else:
                intervals.append([tick,tick])
    return dict(dead=dead,flames=flames,spent=[round(v,3) for v in spent])


def compare(original,a,b):
    check(a,339,original)
    check(b,340,original)
    def wind(folder):
        with (folder/"wind.csv").open() as f:
            return list(csv.DictReader(f))[400:]
    assert [n for n,(x,y) in enumerate(zip(wind(a),wind(b)),1) if x!=y]==[340]
    first,left=raw(a)
    second,right=raw(b)
    assert left.keys()==right.keys()
    sites=second.keys()-first.keys()
    assert not first.keys()-second.keys() and sites=={73,74,88,89,105}
    assert all(v["water"]==right[k]["water"] for k,v in left.items())
    assert all(v==right[k] for k,v in left.items() if k[0]<=339)
    for field in ("next_dose","heat","rate","spent"):
        changed=min(t for (t,i),r in left.items() if r[field]!=right[t,i][field])
        print("First change",field,"after tick",changed)
    result=[paths(first,left,sites),paths(second,right,sites)]
    print("Spent in extra five trees",[r["spent"][-1] for r in result])
    (board/"paired-data.js").write_text("const pairedFires = "+json.dumps(result,separators=(',',':'))+"\n")


if __name__=="__main__":
    compare(*map(Path,sys.argv[1:]))
