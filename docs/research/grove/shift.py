"""Check a one-transition sensitivity test against the native replays."""
import csv
import json
from pathlib import Path
import sys

folder=Path(__file__).parent
shifts=sorted([367,267,352,357,362,372,377,382,392,417,467,517,710,*range(317,343)])


def read(path):
    with path.open() as f:
        return list(csv.DictReader(f))


def validate(path,complete):
    winds=[(r["wind_x"],r["wind_z"]) for r in read(folder/"wind.csv")[400:]]
    assert len(winds)==800
    assert [i for i in range(1,800) if winds[i]!=winds[i-1]]==[102,367,710]
    native=read(folder/"native-edge.csv")
    result={}
    rows=read(path)
    for row in rows:
        tick,hold,first,next_tree,hits,dead,burning,peak=map(int,[row[k] for k in
            ("shift_tick","outlet_s","first_73","first_74","ignited","dead","burning","peak")])
        assert tick in shifts and hold in (0,12,72) and (tick,hold) not in result
        lost=list(map(int,row["dead_tiles"].split()))
        assert len(lost)==dead and lost==sorted(set(lost))
        assert 0<=dead<=hits<=59 and 0<=burning<=peak<=hits
        for i,start in ((73,first),(74,next_tree)):
            spent=float(row[f"spent_{i}"])
            assert 0<=spent<=14 and 0<=start<=800
            assert bool(start)==bool(spent) and (i in lost)==(spent==14)
        if tick==367:
            control=[r for r in native if int(r["outlet_s"])==hold]
            expected=sorted(i for r in control for i in map(int,r["lost_tiles"].split()))
            assert lost==expected and row["spent"]==control[-1]["spent"]
            assert row["burning"]==control[-1]["burning"]
        result[tick,hold]=row
    print(len(rows),"runs verified")
    if not complete:
        return
    assert len(rows)==3*len(shifts)
    last=None
    for tick in shifts:
        outcome=[(int(result[tick,h]["dead"]),int(result[tick,h]["burning"])) for h in (0,12,72)]
        if outcome!=last:
            print("Shift at",round(tick*.6,1),"seconds. Losses and active flames",outcome)
            last=outcome
    display=[[t,*[[int(result[t,h][k]) for k in ("dead","burning")] for h in (0,12,72)]] for t in shifts]
    (folder/"shift-data.js").write_text("const windShifts = "+json.dumps(display,separators=(',',':'))+"\n")
    with (folder/"shift.csv").open("w") as f:
        writer=csv.DictWriter(f,fieldnames=rows[0].keys(),lineterminator="\n")
        writer.writeheader()
        writer.writerows(result[t,h] for t in shifts for h in (0,12,72))


if __name__=="__main__":
    validate(Path(sys.argv[1]),"--partial" not in sys.argv)
