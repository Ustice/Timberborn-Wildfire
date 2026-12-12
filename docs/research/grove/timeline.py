"""Compare the native sensor runs with their three Unity counterparts."""
import csv
import json
from pathlib import Path
import sys

folder=Path(__file__).parent


def read(path):
    with path.open() as f:
        yield from csv.DictReader(f)


def summarize(sweep, complete, edge=False):
    tile,offset,trigger,total=("101","240",181,800) if edge else ("67","300",243,700)
    controls={int(r["outlet_s"]): r for r in read(sweep) if r["tile"]==tile and r["offset_s"]==offset}
    assert set(controls)=={0,12,72}
    series={}
    filename="native-edge.csv" if edge else "native-window.csv"
    for row in read(folder/filename):
        delay=int(row["outlet_s"])
        sample=series.setdefault(delay,[])
        assert float(row["game_s"])==round(.6*(len(sample)+1),1)
        sample.append([int(row["burning"]),round(float(row["mean_depth"]),4),
                       [int(i) for i in row["lost_tiles"].split()]])
    if complete:
        assert set(series)==set(controls)
    for delay,ticks in series.items():
        assert len(ticks)==total and ticks[-1][0]==0
        control=controls[delay]
        predicted=set(map(int,control["dead_tiles"].split()))
        by_cutoff=[i for tick in ticks[:500] for i in tick[2]]
        by_end=[i for tick in ticks for i in tick[2]]
        assert len(by_end)==len(set(by_end))
        assert ticks[:trigger]==series[0][:trigger]
        assert all(tick[1]==0 for tick in ticks[:trigger])
        if delay:
            assert ticks[trigger][1]==1
        else:
            assert not any(tick[1] for tick in ticks)
        assert set(by_cutoff)==predicted and ticks[499][0]==int(control["burning"])
        print(delay,"at 300s:",len(by_cutoff),"lost,",ticks[499][0],"active,",
              len(set(by_cutoff)^predicted),"different losses vs Unity. At",round(total*.6),"seconds",len(by_end),"lost")
    if complete:
        name,key=("edge-data.js","edgeTicks") if edge else ("timeline-data.js","nativeTicks")
        (folder/name).write_text(f"const {key} = "+json.dumps(series,separators=(',',':'))+"\n")


if __name__=="__main__":
    summarize(Path(sys.argv[1]),"--partial" not in sys.argv,"--edge" in sys.argv)
