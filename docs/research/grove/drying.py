"""Summarize the dry preconditioning experiment at the two-minute endpoint."""
import csv
from pathlib import Path
import sys

source_path = Path(sys.argv[1])
if source_path.name not in {"drying.csv","downwind.csv"}:
    raise ValueError("Expected drying.csv or downwind.csv in the Unity output directory")
target_path = Path(__file__).with_name(source_path.name)
if target_path.resolve() == source_path.resolve():
    raise ValueError("Choose the raw Unity output, not the summary")
with source_path.open() as source:
    samples = list(csv.DictReader(source))
with target_path.open("w") as target:
    out = csv.writer(target, lineterminator="\n")
    out.writerow(["pre_dry_s","moisture_at_start","first_far_sample_s","spent_pines","fuel_consumed"])
    for delay in [0,2,4,6,8,12]:
        rows = [row for row in samples if int(row["start"]) == delay]
        assert len(rows) == 59*121
        far = next((int(row["tick"])//40 for row in rows
                    if int(row["x"]) > 7 and float(row["remaining"]) < float(row["initial"])), None)
        end = [row for row in rows if int(row["tick"]) == 4800]
        assert len(end) == 59 and all(float(row["rate"]) == 0 for row in end)
        spent = sum(float(r["remaining"]) == 0 for r in end)
        loss = sum(float(r["initial"]) - float(r["remaining"]) for r in end)
        if delay == 0:
            assert round(loss,5) == 439.41496 and spent == 47
        moisture = .4 * (1-.018*.025)**(delay*40)
        out.writerow([delay, round(moisture,6), far, spent, round(loss,5)])
