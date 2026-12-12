"""Compress half-second CSV samples to one byte per tile for the mobile replay."""
import csv
import json
import sys
from pathlib import Path

base = Path(sys.argv[1])
root = Path(__file__).parent
runs = {}
totals = {}
with (root / "results.csv").open("w", newline="") as summary:
    out = csv.writer(summary, lineterminator="\n")
    out.writerow(["stand", "trial", "scale", "trees", "ignited", "beyond_column_7", "first_beyond_s", "fuel_spent", "fuel_spent_beyond_7"])
    for stand in ("patch", "connected"):
        for name in ("wind", "still", "wet", "early", "late", "wide", "flood", "gap"):
            totals[stand + "-" + name] = []
            for scale in (2, 3, 4):
                key = f"{stand}-{name}-{scale}"
                frames = [["."] * 84 for _ in range(121)]
                burnt = {}
                remaining = 0
                spent_beyond = 0
                count = 59 if stand == "patch" else 47
                if name == "gap":
                    count -= 5 if stand == "patch" else 4
                folder = base if stand == "patch" else base / stand
                with (folder / f"{name}-{scale}.csv").open() as source:
                    for row in csv.DictReader(source):
                        x, z, tick = (int(row[k]) for k in ("x", "z", "tick"))
                        fuel, rate = float(row["fuel"]), float(row["rate"])
                        assert 0 <= rate <= 1 and 0 <= fuel <= 14
                        i = x - 1 + 14 * (z - 1)
                        frames[0][i] = "P"
                        if fuel < 14:
                            burnt.setdefault((x, z), tick / 40)
                        if tick == 2400:
                            remaining += fuel
                            if x > 7:
                                spent_beyond += 14 - fuel
                        status = str(min(9, int(rate * 10))) if rate else "X" if not fuel else "s" if fuel < 14 else "P"
                        frames[tick // 20][i] = status
                assert all(f.count(".") == 84 - count for f in frames)
                beyond = [t for (x, z), t in burnt.items() if x > 7]
                out.writerow([stand, name, scale, count, len(burnt), len(beyond), min(beyond, default=""), round(count*14-remaining, 2), round(spent_beyond, 4)])
                totals[stand + "-" + name].append(round(spent_beyond, 4))
                runs[key] = ["".join(f) for f in frames]
(root / "grove.js").write_text("const runs=" + json.dumps(runs, separators=(",", ":")) + "\n")
with (root / "grove.js").open("a") as js:
    js.write("const totals=" + json.dumps(totals) + "\n")
