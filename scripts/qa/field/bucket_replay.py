"""Build a small paired playback from verified game traces and Unity replays."""
import json
from pathlib import Path
import re
import sys
from check_buckets import verify
from check_trace import samples
from check_window import board, pines


def event(table,tile,tick):
    intervals=table.setdefault(tile,[])
    if intervals and intervals[-1][1]==tick-1:
        intervals[-1][1]=tick
    else:
        intervals.append([tick,tick])


def results(folder,game):
    log=(folder/"run.log").read_text()
    assert "TRACE 47200 native tree samples matched" in log
    assert "Exiting batchmode successfully" in log
    assert (folder/"trees.csv").read_bytes()==(game/"trees.csv").read_bytes()
    rows=re.findall(r"^TRACE (.+?)(?:, result | result )(.+)$",log,re.M)
    assert [r[0] for r in rows]==["47200 native tree samples matched","channel=True outside=False",
                                   "channel=False outside=True","channel=False outside=False"]
    masks=[]
    for _,line in rows:
        caught,dead,burning,peak,spent,tiles=line.split(',')
        ids=list(map(int,tiles.split()))
        assert int(dead)==len(set(ids)) and int(burning)==0
        masks.append(ids)
    return masks


def record(cohort,game,unity):
    wind,summary,deaths=verify(cohort,game)
    masks=results(unity,game)
    assert sorted(deaths)==masks[0]
    fire,wet={},{}
    for step,i,r in samples(game,allow_spill=True):
        if float(r["rate"])>0:
            event(fire,i,step//4)
        if float(r["water"])>0:
            event(wet,i,step//4)
    charges=[int(s)//4 for s in re.findall(r"^GROVE bucket (\d+) \d+$",(game/"game.log").read_text(),re.M)]
    return dict(masks=masks,fire=fire,wet=wet,dead={i:s//4 for i,s in deaths.items()},charges=charges)


if __name__=="__main__":
    original,a,ua,b,ub=map(Path,sys.argv[1:])
    assert [(x/"bucket-route").read_text().strip() for x in (a,b)]==["runners","relay"]
    cohort=pines(original,original=True)
    runs=[record(cohort,a,ua),record(cohort,b,ub)]
    assert runs[0]["masks"][-1]==runs[1]["masks"][-1]
    data=dict(sites=sorted(cohort),runs=runs)
    print("All / channel / outside / neither",[[len(v) for v in r["masks"]] for r in runs])
    (board/"bucket-data.js").write_text("const bucketData = "+json.dumps(data,separators=(',',':'))+"\n")
