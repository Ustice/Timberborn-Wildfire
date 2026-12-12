"""Compare native aggregate fuel to the independent editor export at shared ticks."""
import csv
from pathlib import Path
from statistics import median
import sys

rows = [line.split() for line in Path(sys.argv[1]).read_text().splitlines()]
dry, wet = rows[:100], rows[100:]
for trial, flag in ((dry, "False"), (wet, "True")):
    assert [(row[0], int(row[1])) for row in trial] == [(flag, t) for t in range(24, 2401, 24)]
assert all(float(row[2]) == 0 for row in dry)
assert all((float(row[2]) == 0 if int(row[1]) <= 144 else 0 < float(row[2]) <= 1) for row in wet)
assert all(a[1:6] == b[1:6] for a, b in zip(dry[:6], wet[:6]))
assert float(dry[-1][5]) == 378 and all(float(row[5]) == 0 for row in wet)
print("Median tick ms", median(float(row[6]) for row in rows))
with Path(sys.argv[2]).open() as source:
    reference = list(csv.DictReader(source))
for _, tick, _, _, spent, beyond, _ in dry[4::5]:
    trees = [tree for tree in reference if tree["tick"] == tick]
    assert len(trees) == 47
    for minimum_x, total in ((1, spent), (8, beyond)):
        group = [tree for tree in trees if int(tree["x"]) >= minimum_x]
        expected = sum(14 - float(tree["fuel"]) for tree in group)
        # Editor rounds individual fuel values to four decimals.
        assert abs(expected - float(total)) <= len(group)*.00005 + .0000005, (tick,expected,total)
print("20 matching dry checkpoints and paired intervention verified")
