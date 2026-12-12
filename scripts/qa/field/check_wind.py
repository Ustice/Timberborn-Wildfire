"""Extract portable wind inputs and outcomes from a paced settlement trial."""
import csv
from pathlib import Path
import re
from statistics import median, quantiles
import struct
import sys
from check_aftermath import compare, pines


def f32(value):
    return struct.unpack("<f",struct.pack("<f",float(value)))[0]


def extract(log, target):
    inputs = [line.split()[2:] for line in log.splitlines() if line.startswith("GROVE wind ")]
    reports = [line.split()[2:] for line in log.splitlines() if line.startswith("STAND data ")]
    deaths = re.findall(r"^GROVE death (\d+) (\d+) \d+$",log,re.M)
    assert len(inputs)==len(reports)==1200
    assert "GROVE pace 6" in log and "STAND done" in log
    assert "Exception:" not in log and "Shader error" not in log
    weather = None
    rows = []
    for n, ((start,x,y,strength,u,v),(wet,step,water,burning,spent,far,ms)) in enumerate(zip(inputs,reports)):
        assert int(start)==4*n and int(step)==4*n+4
        assert wet=="False" and float(water)==0
        assert f32(f32(x)*f32(strength))==f32(u)
        assert f32(-f32(y)*f32(strength))==f32(v)
        if (u,v)!=weather:
            weather=(u,v)
            print(f"At {n*.6:.1f}s wind {u} {v}")
        lost = [tile for tick,tile in deaths if tick==step]
        rows.append([step,x,y,strength,u,v,burning,spent,far," ".join(lost)])
    with target.open("w") as stream:
        writer=csv.writer(stream,lineterminator="\n")
        writer.writerow(["step","direction_x","direction_y","strength","wind_x","wind_z",
                         "burning","spent","right_half_spent","exhausted_tiles"])
        writer.writerows(rows)
    costs = [float(row[-1]) for row in reports[10:]]
    print("Median %.3f, p95 %.3f ms" % (median(costs),quantiles(costs,n=20)[-1]))


if __name__=="__main__":
    folder=Path(sys.argv[2])
    log=(folder/"game.log").read_text()
    compare(pines(sys.argv[1],original=True),pines(folder/"aftermath.timber"),log)
    extract(log,Path(sys.argv[3]))
