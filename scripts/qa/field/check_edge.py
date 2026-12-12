"""Follow a candidate reversal at the end of 480 continuous weather seconds."""
import csv
from pathlib import Path
import sys
from check_aftermath import pines
from check_window import read_trial, trace, write_trace


def check(original, study, folders):
    before=pines(original,original=True)
    with study.open() as f:
        refs={(int(r["outlet_s"]),int(r["tick"])):r for r in csv.DictReader(f)
              if r["tile"]=="101" and r["offset_s"]=="240"}
    summary=[]
    for delay, folder in zip((0,12,72),folders):
        wind,rows,step,deaths,_,_=read_trial(before,folder,delay,offset=240,tile=101)
        assert step==181*4 and len(rows)==800
        summary.extend(trace(delay,rows,deaths))
        if not delay:
            base=wind,rows,deaths
        else:
            a,b,d=base
            assert a==wind and rows[:181]==b[:181]
            print("Spared",sorted(d.keys()-deaths.keys()),"new losses",sorted(deaths.keys()-d.keys()))
        for tick in (500,800):
            ref=refs[delay,tick]
            expected=set(map(int,ref["dead_tiles"].split()))
            observed={i for i,t in deaths.items() if t<=tick*4}
            assert expected==observed and int(ref["burning"])==int(rows[tick-1][3])
            delta=round(float(rows[tick-1][4])-float(ref["spent"]),6)
            # Unity uses the mean strip depth. Pin the differences observed
            # with native trunk-specific water instead of hiding them.
            assert delta=={(12,500):.282291,(72,500):-.041694,(72,800):.000509}.get((delay,tick),0)
            print(tick,"ticks, Unity",len(expected),"native",len(observed),
                  "different tiles",sorted(expected^observed),"fuel delta",delta)

    if len(folders)==3:
        write_trace("native-edge.csv",summary)


if __name__=="__main__":
    assert 4<=len(sys.argv)<=6
    check(sys.argv[1],Path(sys.argv[2]),list(map(Path,sys.argv[3:])))
