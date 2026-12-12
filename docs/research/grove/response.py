"""Summarize sampled Unity grove states without publishing individual save data."""
import csv
from collections import defaultdict
from pathlib import Path
import sys

trials = defaultdict(dict)
with Path(sys.argv[1]).open() as source:
    for row in csv.DictReader(source):
        key = (int(row["release"]), row["mode"])
        step, tile = int(row["step"]), int(row["tile"])
        states = trials[key].setdefault(step,{})
        assert tile not in states
        states[tile] = (float(row["initial"]), float(row["remaining"]))
assert len(trials) == 16
with Path(__file__).with_name("response.csv").open("w") as output:
    writer = csv.writer(output,lineterminator="\n")
    writer.writerow(["start_s","drainage","dead","spent","downwind_spent","first_downwind_sample_s"])
    for (release,mode), samples in sorted(trials.items()):
        assert list(samples) == list(range(24,4801,24))
        assert all(len(states)==59 and states.keys()==samples[24].keys() for states in samples.values())
        first = next((step/40 for step,states in samples.items()
                      if any(i%16>7 and a>b for i,(a,b) in states.items())),None)
        final = samples[4800]
        dead = sum(a>b==0 for a,b in final.values())
        spent = sum(a-b for a,b in final.values())
        far = sum(a-b for i,(a,b) in final.items() if i%16>7)
        writer.writerow([release*24/40 if release>=0 else "",mode if release>=0 else "dry",
                         dead,round(spent,6),round(far,6),first])
