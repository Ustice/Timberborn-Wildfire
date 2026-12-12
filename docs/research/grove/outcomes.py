"""Reduce full-precision GPU study samples to compact, classified mobile frames."""
from collections import defaultdict
import csv
import json
from pathlib import Path
import sys

root = Path(__file__).parent
runs = defaultdict(dict)
with Path(sys.argv[1]).open() as source:
    for row in csv.DictReader(source):
        start, tick, x, y = (int(row[k]) for k in ("start","tick","x","y"))
        assert 1 <= x <= 14 and 1 <= y <= 6 and tick % 40 == 0
        index = (y-1)*14+x-1
        sample = runs[start].setdefault(tick//40,{})
        initial, remaining, rate = (float(row[k]) for k in ("initial","remaining","rate"))
        assert index not in sample and 0 <= remaining <= initial <= 14 and 0 <= rate <= 1
        sample[index] = (initial, remaining, rate)

assert sorted(runs) == [-1,0,8,16,24,32,40]
baseline = runs[-1][0]
assert len(baseline) == 59
tiles = sorted(baseline)
data = {"trees":[[i,round(baseline[i][0],3)] for i in tiles], "trials":{}}
for start, trial in runs.items():
    assert sorted(trial) == list(range(121)) and trial[0] == baseline
    frames = []
    for t in range(121):
        sample = trial[t]
        assert sorted(sample) == tiles
        codes = ""
        spent = 0
        for i in tiles:
            initial, left, rate = sample[i]
            assert initial == baseline[i][0] and left <= trial[max(t-1,0)][i][1]
            spent += initial - left
            codes += "F" if rate else "X" if not left else "P" if left==initial else "S"
        frames.append([codes,round(spent,3)])
    assert "F" not in codes
    data["trials"][start] = frames
    print(start, codes.count("P"), codes.count("S"), codes.count("X"),round(spent,5))
    if start == -1:
        assert codes.count("P") == 11 and round(spent,5) == 439.41496
(root / "outcomes.js").write_text("const outcomes="+json.dumps(data,separators=(",",":"))+"\n")
