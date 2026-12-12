"""Group contiguous flame readings for the eight-minute native comparison."""
import csv
import json
from pathlib import Path
import sys
from check_trace import samples
from check_window import board


def intervals(folder, reference):
    spans={}
    counts=[0]*800
    for step,tile,row in samples(folder):
        tick=step//4
        if float(row["rate"])==0:
            continue
        counts[tick-1]+=1
        times=spans.setdefault(tile,[])
        if times and times[-1][1]==tick-1:
            times[-1][1]=tick
        else:
            times.append([tick,tick])
    assert counts==reference
    return spans


def write(folders):
    data={}
    with (board/"native-edge.csv").open() as f:
        rows=list(csv.DictReader(f))
    for delay,folder in zip((0,12,72),folders):
        counts=[int(r["burning"]) for r in rows if int(r["outlet_s"])==delay]
        data[delay]=intervals(folder,counts)
        print(delay,"second hold,",len(data[delay]),"trees observed burning,",sum(counts),"burning tree samples")
    (board/"edge-fire.js").write_text("const edgeFire = "+json.dumps(data,separators=(',',':'))+"\n")


if __name__=="__main__":
    assert len(sys.argv)==4
    write(list(map(Path,sys.argv[1:])))
