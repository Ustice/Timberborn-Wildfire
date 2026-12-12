"""Check matched dry and paid scenarios. Publish only a complete set."""
from collections import Counter, defaultdict
import csv
import json
from pathlib import Path
import sys

folder = Path(__file__).parent


def rows(path):
    with path.open() as stream:
        yield from csv.DictReader(stream)


def audit(path, complete=True):
    tiles = {int(row["x"])+16*int(row["y"]) for row in rows(folder/"pines.csv") if row["stand"]=="patch"}
    assert len(tiles)==59
    controls = {int(row["offset_s"]):row for row in rows(folder/"windows.csv") if row["source"]=="native"}
    assert set(controls)==set(range(0,421,30))
    trials = defaultdict(dict)
    for row in rows(path):
        tile,offset,delay,tick,fires,dead,burning,peak = (int(row[k]) for k in
            ("tile","offset_s","outlet_s","trigger_tick","ignited","dead","burning","peak"))
        assert tile in tiles and offset in controls and delay in (0,12,72)
        assert 0<=tick<=500 and (tick or delay==0)
        assert 0<=dead<=fires<=59 and 0<=burning<=peak<=fires
        assert 0<float(row["spent"])<=592
        lost = [int(x) for x in row['dead_tiles'].split()]
        assert len(lost)==dead and lost==sorted(set(lost)) and set(lost)<=tiles
        if tile==67 and delay==0:
            ref=controls[offset]
            for key in ("ignited","spent","peak_burning","exhausted","burning_at_300s"):
                column={"peak_burning":"peak","exhausted":"dead","burning_at_300s":"burning"}.get(key,key)
                assert ref[key]==row[column], (offset,key)
        case=trials[tile,offset]
        assert delay not in case
        case[delay]=(tick, fires, dead, burning, peak, float(row["spent"]), lost)

    if complete:
        assert set(trials)=={(tile,t) for tile in tiles for t in controls}
    result={}
    totals=Counter()
    for (tile,offset),case in trials.items():
        base=case[0]
        tick=base[0]
        assert set(case)==({0,12,72} if tick else {0})
        assert all(x[0]==tick for x in case.values())
        if tick:
            totals['triggered']+=1
            for delay in (12,72):
                change=base[2]-case[delay][2]
                totals[delay,'fewer' if change>0 else 'more' if change<0 else 'equal']+=1
                totals[delay,'net']+=change
                if case[delay][3] or base[3]:
                    totals[delay,'active']+=1
                if set(case[delay][6])-set(base[6]):
                    totals[delay,'new_losses']+=1
        result.setdefault(tile,{})[offset]=[case[d] for d in sorted(case)]
    print(len(trials),"cases,",len(result),"starting pines,",totals['triggered'],"triggered")
    for delay in (12,72):
        print(delay, {k:totals[delay,k] for k in ("fewer","equal","more","net","active","new_losses")})
    return result


if __name__=="__main__":
    full="--partial" not in sys.argv
    data=audit(Path(sys.argv[1]),full)
    if full:
        (folder/"sweep-data.js").write_text("const sweepData = "+json.dumps(data,separators=(',',':'))+"\n")
