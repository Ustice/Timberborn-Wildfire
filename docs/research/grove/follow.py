"""Compare matched fire trajectories at the cutoff, wind boundary and end."""
from collections import defaultdict
import json
from pathlib import Path
import sys
from sweep import rows, folder


def read(path, complete):
    data=json.loads((folder/"sweep-data.js").read_text().split(" = ",1)[1])
    selected={(int(site),int(offset)):case for site,weather in data.items() for offset,case in weather.items()
              if int(site)%16!=7 and len(case)==3}
    assert len(selected)==61
    groups=defaultdict(dict)
    for row in rows(path):
        site,offset,delay,trigger,tick,hits,dead,burning,peak,last,cold=(int(row[k]) for k in
            ("tile","offset_s","outlet_s","trigger_tick","tick","ignited","dead","burning","peak","last_flame","cold"))
        step=(500,1200-offset*5//3,1200).index(tick)
        plan=(0,12,72).index(delay)
        key=site,offset
        seed=selected[key][plan]
        assert trigger==seed[0] and seed[1]<=hits<=59 and 0<=dead<=hits and 0<=burning<=peak<=hits
        assert 0<last<=tick and bool(burning)==(last==tick)
        assert 0<=float(row["air_heat"])<=float(row["limit"])+1e-6
        assert not cold or last<cold<=tick
        spent=float(row["spent"])
        lost=list(map(int,row["dead_tiles"].split()))
        assert lost==sorted(set(lost)) and len(lost)==dead and all(str(i) in data for i in lost)
        if not step:
            assert seed==[trigger,hits,dead,burning,peak,spent,lost]
        g=groups[key]
        assert (step,plan) not in g
        if step:
            prev=g[step-1,plan]
            assert set(prev[2])<=set(lost) and prev[0]<=hits and prev[3]<=spent
            if prev[4]:
                assert prev[:5]==[hits,burning,lost,spent,cold]
        g[step,plan]=[hits,burning,lost,spent,cold,last,tick]
    if complete:
        assert groups.keys()==selected.keys()
    assert all(len(g)==9 for g in groups.values())
    return groups


def audit(groups):
    print(len(groups),"outside ignitions with releases")
    for step,label in enumerate(["5 minutes","end of recording","12 minutes"]):
        for plan in (1,2):
            pairs=[(g[step,0],g[step,plan]) for g in groups.values()]
            gaps=[len(d[2])-len(w[2]) for d,w in pairs]
            print(label, (0,12,72)[plan],"fewer/equal/more",sum(x>0 for x in gaps),gaps.count(0),sum(x<0 for x in gaps),
                  "net",sum(gaps),"pairs active",sum(bool(d[1] or w[1]) for d,w in pairs),
                  "new losses",sum(bool(set(w[2])-set(d[2])) for d,w in pairs))
    final=[g[2,plan] for g in groups.values() for plan in range(3)]
    print("Cooled",sum(bool(v[4]) for v in final),"of",len(final),
          "potential ticks avoided",sum(1200-v[4] for v in final if v[4]),
          "of",len(final)*1200)
    print("After repeat, lost additional trees",sum(g[1,p][2]!=g[2,p][2] for g in groups.values() for p in range(3)))


if __name__=="__main__":
    full="--partial" not in sys.argv
    groups=read(Path(sys.argv[1]),full)
    audit(groups)
    if full:
        result={f"{site}-{offset}":[[g[step,p] for p in range(3)] for step in (1,2)] for (site,offset),g in groups.items()}
        (folder/"follow-data.js").write_text("const followData = "+json.dumps(result,separators=(',',':'))+"\n")
