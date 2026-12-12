"""Summarize the connected stand timing and feedback sweep."""
import csv
import sys
from pathlib import Path

folder = Path(sys.argv[1])
paths = sorted(folder.glob("*-*-*-*.csv"))
assert len(paths) == 27
with Path(__file__).with_suffix(".csv").open("w", newline="") as output:
    table = csv.writer(output, lineterminator="\n")
    table.writerow(["scale", "start_s", "feedback_ms", "pressure_iterations", "first_loss_s", "peak_heat", "downwind_fuel_lost"])
    for path in paths:
        scale, delay, interval, pressure = map(int, path.stem.split("-"))
        with path.open() as source:
            rows = [r for r in csv.DictReader(source) if int(r["x"]) > 7]
        assert len(rows) == 27 * 120
        times = [int(r["tick"]) / 40 for r in rows if float(r["fuel"]) < 14]
        peak = max(float(r["heat"]) for r in rows)
        loss = sum(14 - float(r["fuel"]) for r in rows if r["tick"] == "2400")
        table.writerow([scale, delay/40, interval*25, pressure, min(times, default=""), peak, round(loss,4)])
