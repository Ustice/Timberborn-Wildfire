"""Test the 300-second weather window in a disposable settlement."""
import csv
import json
import zipfile
from pathlib import Path
import re
import sys
from check_aftermath import compare, pines
from check_tank import stock
from check_scars import fuel_records

board = Path(__file__).resolve().parents[3] / "docs/research/grove"


def verify_replacements(before, after, archive):
    # Accept a new living sapling only with an absent original, a logged
    # death for that original tile and a fully spent scar under its old ID.
    changed={i for i in before if before[i][0]!=after[i][0]}
    if not changed:
        return changed
    with zipfile.ZipFile(archive) as save:
        entities={e["Id"]:e for e in json.loads(save.read("world.json"))["Entities"]}
    original_ids={identity for identity,_ in before.values()}
    for i in changed:
        identity,dead=after[i]
        assert before[i][0] not in entities and identity not in original_ids and not dead
        growth=entities[identity]["Components"]["Growable"]["GrowthProgress"]
        assert 0<growth<1
        print("New sapling excluded at",i,"growth",growth)
    return changed


def read_trial(before, folder, delay, *, offset=300, tile=67, weather=board/"wind.csv", arrivals=None):
    log = (folder/"game.log").read_text()
    assert "Exception:" not in log and "Shader error" not in log and "STAND done" in log
    start=offset*5//3
    replay=f"GROVE replay {start}\n" in log
    assert replay!=(f"GROVE waited {start}\n" in log) and "GROVE pace 6" in log
    if tile!=67:
        assert f"GROVE ignition tile {tile}\n" in log
    length=1200-start if replay else 1200
    assert "GROVE native dead=0 immature=25 fuel=591.985302" in log
    after = pines(folder/"aftermath.timber")
    replaced=verify_replacements(before,after,folder/"aftermath.timber")
    compare(before,after,log,final_step=4*length,replaced=replaced)
    wind = [s.split()[2:] for s in log.splitlines() if s.startswith("GROVE wind ")]
    reports = [s.split()[2:8] for s in log.splitlines() if s.startswith("STAND data ")]
    assert len(wind)==len(reports)==length
    for n,(v,r) in enumerate(zip(wind,reports)):
        assert int(v[0])==4*n and r[:2]==["True",str(4*n+4)]
    with weather.open() as f:
        recorded=list(csv.reader(f))[start+1:]
    matches=sum(v[1:]==r[1:6] for v,r in zip(wind,recorded))
    print("Matched original wind",matches,"of",len(recorded))
    if replay:
        assert matches==length
        step=payment(log,reports,delay,arrivals)
    else:
        assert "GROVE sensor " not in log and "GROVE tank " not in log and "GROVE opened " not in log
        assert not delay and all(float(r[2])==0 for r in reports)
        step=0
    [caught]=re.findall(r"^GROVE cutoff ([0-9 ]+)$",log,re.M)
    hits=list(map(int,caught.split()))
    assert hits==sorted(set(hits)) and set(hits)<=before.keys()
    deaths={int(tile):int(tick) for tick,tile in re.findall(r"^GROVE death (\d+) (\d+) ",log,re.M)}
    lost=sorted(i for i,t in deaths.items() if t<=2000)
    assert set(lost)<=set(hits) and int(reports[-1][3])==0
    stored=sum(stock(folder/"aftermath.timber").values())
    scars=fuel_records(before,folder/"aftermath.timber",after,replaced=replaced)
    assert f"{sum(a-b for a,b in scars.values()):.6f}"==reports[-1][4]
    print("Delay",delay,"sensor",round(step*.15,1),"stored",stored)
    print("At 300s",len(hits),"caught",len(lost),"dead",reports[499][3],"burning",reports[499][4],"spent")
    print(f"At {length*.6:g}s",len(deaths),"dead",reports[-1][4],"spent")
    return wind,reports,step,deaths,lost,hits


def payment(log,reports,delay,arrivals=None):
    [receipt]=re.findall(r"^GROVE tank stock=(\d+) free=(\d+) floor=(\d+) after=(\d+) volume=(\d+)$",log,re.M)
    total,free,protected,left,volume=map(int,receipt)
    [sensor]=re.findall(r"^GROVE sensor (\d+) delay=(\d+)$",log,re.M)
    step,hold=map(int,sensor)
    assert 0<step<=2000 and step%4==0 and hold==(delay or 72)*20//3
    cost=30 if delay else 0
    assert (free>=protected+30)==bool(delay) and total-left==cost and volume==cost//5
    openings=re.findall(r"^GROVE opened (\d+)$",log,re.M)
    assert openings==([str(step+hold)] if delay else [])
    assert all(float(r[2])==0 for r in reports[:step//4])
    pours=re.findall(r"^GROVE bucket (\d+) (\d+)$",log,re.M)
    if arrivals is not None:
        assert volume==len(arrivals)==6
        assert pours==[(str(step+4*t),str(i)) for i,t in enumerate(arrivals,1)]
        first=step//4+arrivals[0]
        assert all(float(r[2])==0 for r in reports[:first])
        assert 0<float(reports[first][2])<=1.00001
    elif delay:
        assert not pours and float(reports[step//4][2])>4.9
    else:
        assert not pours and all(float(r[2])==0 for r in reports)
    print("Receipt",receipt)
    return step


def trace(delay, rows, deaths):
    for n,r in enumerate(rows,1):
        lost_now=sorted(i for i,t in deaths.items() if t==n*4)
        yield [delay,f"{n*.6:.1f}",f"{float(r[2])/5:.7f}",*r[3:]," ".join(map(str,lost_now))]


def write_trace(filename, summary):
    with (board/filename).open("w") as f:
        writer=csv.writer(f,lineterminator="\n")
        writer.writerow(["outlet_s","game_s","mean_depth","burning","spent","far_spent","lost_tiles"])
        writer.writerows(summary)


if __name__=="__main__":
    assert 3<=len(sys.argv)<=5
    before=pines(sys.argv[1],original=True)
    summary=[]
    for delay, directory in zip((0,72,12),sys.argv[2:]):
        wind,rows,step,deaths,lost,hits=read_trial(before,Path(directory),delay)
        summary.extend(trace(delay,rows,deaths))
        if not delay:
            control=wind,rows,step,deaths
        else:
            a,b,c,d=control
            assert a==wind and c==step and rows[:step//4]==b[:step//4]
            print("Compared with dry",len(d.keys()-deaths.keys()),"spared",len(deaths.keys()-d.keys()),"new losses")

    if len(sys.argv)==5:
        write_trace("native-window.csv",summary)
