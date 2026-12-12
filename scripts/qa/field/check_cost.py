"""Check repeated native fire runs and summarize alternating editor timings."""
import csv
import re
from pathlib import Path
from statistics import median, quantiles
import sys
from check_living_pair import trial, pines


def timing(label, values):
    print(label, len(values), "bursts, median %.3f ms, p95 %.3f ms" %
          (median(values),quantiles(values,n=20)[-1]))


def editor(path):
    with path.open() as stream:
        rows = list(csv.DictReader(stream))
    assert [int(row['tick']) for row in rows] == list(range(24,4801,24))
    assert [row['first'] for row in rows] == ['reference','open']*100
    for name in ("reference","open"):
        timing(name,[float(r[name+"_ms"]) for r in rows[10:]])


def native(before, directory):
    dead, rows = trial(before,directory,True)
    log = (directory / "game.log").read_text()
    assert "GROVE gate 600 delay=0" in log
    assert not re.search(r"Exception:|Shader error|not set at kernel|Kernel .*invalid", log)
    timing(directory.name,[float(r.split()[-1]) for r in log.splitlines() if r.startswith("STAND data ")][10:])
    return dead, rows, re.findall(r"^GROVE death .*",log,re.M)


if __name__ == "__main__":
    editor(Path(sys.argv[1]))
    if len(sys.argv) > 2:
        before = pines(sys.argv[2],original=True)
        assert native(before,Path(sys.argv[3])) == native(before,Path(sys.argv[4]))
        print("Matching native deaths and 200 aggregate samples")
