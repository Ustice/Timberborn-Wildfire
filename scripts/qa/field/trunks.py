"""Export the exact game water inputs for the native comparison."""
import csv
from itertools import groupby
from pathlib import Path
import sys
from check_trace import samples
from check_window import board

trunks=(23,39,55,71,103)


def write(folders):
    table=[]
    for hold,folder in zip((0,12,72),folders):
        rows=groupby(samples(folder),key=lambda observation:observation[0])
        for step,group in rows:
            depths={i:row["water"] for _,i,row in group}
            assert tuple(i for i in depths if i%16==7)==trunks
            assert all(not float(v) for i,v in depths.items() if i not in trunks)
            table.append([hold,step//4,*[depths[i] for i in trunks]])
        assert step==3200
    assert len(table)==2400
    with (board/"trunks.csv").open("w") as f:
        writer=csv.writer(f,lineterminator="\n")
        writer.writerow(["delay","tick",*trunks])
        writer.writerows(table)


if __name__=="__main__":
    assert len(sys.argv)==4
    write(list(map(Path,sys.argv[1:])))
