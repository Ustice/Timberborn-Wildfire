"""Summarize native contact and damage at two gameplay cadences."""
from pathlib import Path
from statistics import median

folder = Path(__file__).parent
dry = [s.split() for s in (folder / "paced.trace").read_text().splitlines()]
for name, steps in (("late",24),("paced-water",4)):
    trial = [s.split() for s in (folder / f"{name}.trace").read_text().splitlines()]
    assert [(row[0],int(row[1])) for row in trial] == [("True",t) for t in range(steps,2401,steps)]
    if steps == 4:
        assert [row[1:6] for row in trial[:78]] == [row[1:6] for row in dry[:78]]
    depth = {int(r[1]):float(r[2])/4 for r in trial}
    assert all(0 <= d <= 1 for d in depth.values())
    assert all(d == 0 for t,d in depth.items() if t <= 312)
    assert all(d > .9 for t,d in depth.items() if 312 < t <= 792)
    end = next(t for t,d in depth.items() if t > 792 and d == 0)
    assert all(d == 0 for t,d in depth.items() if t >= end)
    assert end-792 == 14*steps
    assert all(float(r[5]) == 0 for r in trial)
    assert float(trial[-1][4]) > 224 and int(trial[-1][3]) == 0
    print(name, "depth at opening",depth[792],"first dry checkpoint",end*.6/steps,
          "drain in solver seconds",(end-792)/40, "far spent",trial[-1][5],
          "median ms",median(float(r[6]) for r in trial))
