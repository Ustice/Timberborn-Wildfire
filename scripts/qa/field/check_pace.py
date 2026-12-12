"""Verify the paced dry run against every fast dry checkpoint."""
from pathlib import Path
from statistics import median, quantiles

root = Path(__file__).parent
fast = [s.split() for s in (root / "grove.trace").read_text().splitlines() if s.startswith("False ")]
paced = [s.split() for s in (root / "paced.trace").read_text().splitlines()]
assert len(fast) == 100
assert [int(row[1]) for row in paced] == list(range(4, 2401, 4))
for reference, sample in zip(fast, paced[5::6]):
    assert reference[:6] == sample[:6], (reference, sample)
for mode, rows in (("captured fast", fast), ("uncaptured paced", paced)):
    times = [float(row[6]) for row in rows]
    print(mode, "median", median(times), "p95", quantiles(times, n=100, method="inclusive")[94],
          "max", max(times), "total ms", round(sum(times), 2))
for label, column in (("first flame", 3), ("breach", 5)):
    tick = next(n for n, row in enumerate(paced, 1) if float(row[column]) > 0)
    print(label, "tick", tick, "game seconds", tick*.6, "at 3x", tick*.2)
