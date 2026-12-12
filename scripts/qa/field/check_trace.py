"""Check a recorded-wind trees.csv against the trial log at every exchange."""
import csv
import math
from pathlib import Path
import re
import sys


def samples(folder, *, allow_spill=False, count=59, width=16, harvested=None):
    log=(folder/"game.log").read_text()
    assert "STAND done" in log and "Exception:" not in log
    rows=(line.split() for line in log.splitlines() if line.startswith("STAND data "))
    reports={int(s[3]):s[4:8] for s in rows}
    deaths={int(tile):int(step) for step,tile in re.findall(r"^GROVE death (\d+) (\d+) ",log,re.M)}
    assert reports and list(reports)==list(range(4,max(reports)+1,4))
    with (folder/"trees.csv").open() as f:
        reader=csv.DictReader(f)
        previous={}
        for step,report in reports.items():
            current={}
            contact=burning=0
            on_site=harvested and step<=harvested[1]
            for _ in range(count+int(bool(on_site))):
                r=next(reader)
                tile=int(r["tile"])
                assert int(r["step"])==step and tile not in current
                depth,heat,moisture,rate,spent,dose=(float(r[k]) for k in ("water","heat","moisture","rate","spent","next_dose"))
                assert 0<=depth<=1 and 0<=moisture<=1 and 0<=rate<=1
                assert 0<=heat<math.inf and 0<=dose<math.inf
                assert previous.get(tile,0)<=spent<=14
                if step>deaths.get(tile,step):
                    assert spent==previous[tile] and not rate
                current[tile]=spent
                burning+=rate>0
                if tile%width==7:
                    contact+=depth
                if depth and not allow_spill:
                    assert tile%width==7
                yield step,tile,r
            assert abs(contact-float(report[0]))<.000001 and burning==int(report[1])
            if harvested and step==harvested[1]+4:
                assert previous.pop(harvested[0])==0
            assert not previous or current.keys()==previous.keys()
            assert f"{sum(current.values()):.6f}"==report[2]
            assert f"{sum(v for i,v in current.items() if i%width>=width//2):.6f}"==report[3]
            previous=current
        assert next(reader,None) is None


def compare(original,scripted,interactive,delay):
    from check_aftermath import pines
    from check_window import read_trial
    before=pines(original,original=True)
    a=read_trial(before,scripted,delay,offset=240,tile=101)
    b=read_trial(before,interactive,delay,offset=240,tile=101)
    assert a==b, "Interactive wind, depths, fire or mortality differed from scripted trial"
    log=(interactive/"game.log").read_text()
    assert "GROVE plan open=False automatic=True" in log
    assert re.findall(r"^GROVE release (.*)$",log,re.M)==(["724 sensor"] if delay else [])
    print("Matched all 800 exchanges including trunk depth sums and mortality")


if __name__=="__main__":
    print(sum(1 for row in samples(Path(sys.argv[1]))),"tree observations checked")
    if len(sys.argv)>2:
        compare(Path(sys.argv[2]),Path(sys.argv[3]),Path(sys.argv[1]),int(sys.argv[4]))
