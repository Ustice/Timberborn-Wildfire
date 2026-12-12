"""Verify native water and recorded wind against two hypothetical arrival schedules."""
from pathlib import Path
import sys
from check_trace import samples
from check_window import pines, read_trial


def verify(before,folder):
    mode=(folder/"bucket-route").read_text().strip()
    # Hand-calculated whole-tick ceilings for three workers at 23 tiles.
    arrivals={"runners":[30,31,32,73,74,75],"relay":[29,44,58,73,87,102]}[mode]
    wind,rows,start,deaths,_,_=read_trial(before,folder,72,offset=240,tile=101,arrivals=arrivals)
    assert start==724 and len(rows)==800
    trace=list(samples(folder,allow_spill=True))
    assert len(trace)==47200
    first=start+arrivals[0]*4
    assert all(float(r["water"])==0 for step,_,r in trace if step<=first)
    spill=[(s,t,float(r["water"])) for s,t,r in trace if t%16!=7 and float(r["water"])>0]
    if spill:
        print("Water beyond walls",len(spill),"samples",len(set(t for _,t,_ in spill)),
              "pines, first at",spill[0][0]*.15,"seconds, peak",max(v for _,_,v in spill))
    else:
        print("No water at original pines outside channel")
    print(mode,"water added at",[round((start//4+i)*.6,1) for i in arrivals])
    print("Peak contact",max(float(r[2]) for r in rows),"across five trunks")
    return wind,rows,deaths


if __name__=="__main__":
    cohort=pines(sys.argv[1],original=True)
    trials=[verify(cohort,Path(arg)) for arg in sys.argv[2:]]
    if len(trials)==2:
        (a,x,u),(b,y,v)=trials
        assert a==b and x[:210]==y[:210]
        print("Only lost in first",sorted(u.keys()-v.keys()),"only in second",sorted(v.keys()-u.keys()))
