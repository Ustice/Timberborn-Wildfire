"""Compare a CLOCK probe trace with the independently recorded Unity trial."""
import csv
import sys
from pathlib import Path

here = Path(__file__).parent
trace = Path(sys.argv[1]) if len(sys.argv) > 1 else here / "clock.trace"
rows = [s.split()[1:] for s in trace.read_text().splitlines() if s.startswith("CLOCK ")]
with (here / "../../../docs/research/tree/tree.csv").open() as source:
    expected = [r for r in csv.DictReader(source) if r["trial"] == "Immersion" and r["fraction"] == "0"]

normal, fast = [[r[2:] for r in rows if r[:2] == ["sample", trial]] for trial in ("0", "1")]
assert len(normal) == len(expected) == 36
assert normal == fast
fields = ["fuel", "heat", "moisture", "rate"]
errors = []
for sample, reference in zip(normal, expected):
    assert sample[0] == reference["tick"]
    errors.extend(abs(float(v) - float(reference[f])) for v, f in zip(sample[1:], fields, strict=True))
assert all(e < 1e-6 for e in errors)
hold, held = [r for r in rows if r[0] in ("hold", "held")]
assert hold[0] == "hold" and held[:2] == ["held", "0"] and hold[2:] == held[2:]
assert 0 < float(hold[3]) < 14
assert [r[1:5] for r in rows if r[0] == "finish"] == [["0", "1", "0.6", "30"], ["1", "3", "0.6", "30"]]
print(f"36 pairs identical, zero paused ticks, max difference from Unity {max(errors):.3g}")
