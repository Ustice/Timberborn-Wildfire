"""Check consecutive fire archives for repeated deaths and fuel regeneration."""
from pathlib import Path
import math
import re
import sys
from check_scars import fuel_records, read, pines


def verify(before, first, second):
    original = read(before, first)
    archive = second / "aftermath.timber"
    current = pines(archive)
    assert all(current[tile][0]==value[0] for tile,value in before.items())
    final = fuel_records(before,archive,current)
    assert original.keys() <= final.keys()
    log = (second / "game.log").read_text()
    assert "GROVE second ignition 23" in log and "Exception:" not in log
    old = {i for i,(_,left) in original.items() if not left}
    new = [int(i) for i in re.findall(r"^GROVE death \d+ (\d+) \d+$",log,re.M)]
    assert len(old)==28 and 23 in new
    assert len(new)==len(set(new)) and not old.intersection(new)
    assert old.union(new)=={i for i in before if current[i][1]}
    for i,(start,left) in original.items():
        size,remaining = final[i]
        if i in old:
            assert (start,left)==(size,remaining)
        assert size-remaining >= start-left-1e-12
    totals = [float(row.split()[6]) for row in log.splitlines() if row.startswith("STAND data ")]
    assert len(totals)==200 and totals[0]==279.592076
    assert all(x<=y for x,y in zip(totals,totals[1:]))
    assert math.isclose(sum(a-b for a,b in final.values()), totals[-1], rel_tol=0, abs_tol=1e-6)
    print("Preserved",len(old),"empty records,",len(new),"additional deaths, total spent",totals[-1])


if __name__=="__main__":
    verify(pines(sys.argv[1],original=True),Path(sys.argv[2]),Path(sys.argv[3]))
