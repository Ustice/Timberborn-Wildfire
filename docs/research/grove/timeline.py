"""Compare the native sensor runs with their three Unity counterparts."""
import csv
import json
from pathlib import Path
import sys

folder=Path(__file__).parent


def read(path):
    with path.open() as f:
        yield from csv.DictReader(f)


def summarize(sweep, complete):
    controls={int(r["outlet_s"]): r for r in read(sweep) if r["tile"]=="67" and r["offset_s"]=="300"}
    assert set(controls)=={0,12,72}
    series={}
    for row in read(folder/"native-window.csv"):
        delay=int(row["outlet_s"])
        sample=series.setdefault(delay,[])
        assert float(row["game_s"])==round(.6*(len(sample)+1),1)
        sample.append([int(row["burning"]),round(float(row["mean_depth"]),4),
                       [int(i) for i in row["lost_tiles"].split()]])
    if complete:
        assert set(series)==set(controls)
    for delay,ticks in series.items():
        assert len(ticks)==700 and ticks[-1][0]==0
        control=controls[delay]
        predicted=set(map(int,control["dead_tiles"].split()))
        by_cutoff=[i for tick in ticks[:500] for i in tick[2]]
        by_end=[i for tick in ticks for i in tick[2]]
        assert len(by_end)==len(set(by_end))
        assert ticks[:243]==series[0][:243]
        assert all(tick[1]==0 for tick in ticks[:243])
        if delay:
            assert ticks[243][1]==1
        else:
            assert not any(tick[1] for tick in ticks)
            assert set(by_cutoff)==predicted and ticks[499][0]==int(control["burning"])
        print(delay,"at 300s:",len(by_cutoff),"lost,",ticks[499][0],"active,",
              len(set(by_cutoff)^predicted),"different losses vs Unity. At 420s:",len(by_end),"lost")
    if complete:
        (folder/"timeline-data.js").write_text("const nativeTicks = "+json.dumps(series,separators=(',',':'))+"\n")


if __name__=="__main__":
    summarize(Path(sys.argv[1]),"--partial" not in sys.argv)
