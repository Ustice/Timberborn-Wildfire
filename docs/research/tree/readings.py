import csv
import json
from pathlib import Path

root = Path(__file__).parent
rows = list(csv.DictReader((root / "tree.csv").open()))
data = {}
for name in ["Overhead", "Shallow", "Immersion"]:
    samples = [r for r in rows if r["trial"] == name and r["fraction"] == "0"]
    assert [int(r["tick"]) for r in samples] == list(range(20, 721, 20))
    fields = ["fuel", "heat", "moisture", "rate", "smoke", "ash"]
    data[name] = [[14, 0, 0, 0, 0, 0]] + [[float(r[k]) for k in fields] for r in samples]
(root / "readings.js").write_text("const readings=" + json.dumps(data) + "\n")
