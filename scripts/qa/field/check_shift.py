"""Change only the switch between two recorded winds, then verify a live replay."""
import csv
from pathlib import Path
import sys
from check_window import board, pines, read_trial
from check_trace import samples


def shifted(tick):
    assert tick in (339,340)
    with (board/"wind.csv").open() as f:
        rows=list(csv.reader(f))
    assert len(rows)==1201
    first=401
    for i in range(tick,367):
        rows[first+i][1:6]=rows[first+367][1:6]
    return rows


def check(folder,tick,original):
    path=folder/"wind.csv"
    with path.open() as f:
        assert list(csv.reader(f))==shifted(tick)
    _,rows,step,deaths,_,_=read_trial(pines(original,original=True),folder,12,offset=240,tile=101,weather=path)
    assert step==724
    with (board/"shift.csv").open() as f:
        [ref]=[r for r in csv.DictReader(f) if int(r["shift_tick"])==tick and r["outlet_s"]=="12"]
    assert set(deaths)==set(map(int,ref["dead_tiles"].split()))
    assert rows[-1][4]==ref["spent"]
    with (board/"trunks.csv").open() as f:
        water=[r for r in csv.DictReader(f) if r["delay"]=="12"]
    first={}
    for step,tile,r in samples(folder):
        if tile%16==7:
            assert water[step//4-1][str(tile)]==r["water"]
        if float(r["spent"])>0:
            first.setdefault(tile,step//4)
    for i in (73,74):
        assert first.get(i,0)==int(ref[f"first_{i}"])
    print("Verified exact depths, ignition pair, deaths and final fuel at switch",tick)


if __name__=="__main__":
    folder=Path(sys.argv[1])
    tick=int(sys.argv[2])
    if len(sys.argv)==3:
        with (folder/"wind.csv").open("x") as f:
            csv.writer(f,lineterminator="\n").writerows(shifted(tick))
    else:
        check(folder,tick,Path(sys.argv[3]))
