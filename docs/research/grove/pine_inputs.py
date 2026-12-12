"""Extract anonymous local pine positions and initial conditions from a disposable save."""
import csv
import json
from pathlib import Path
import sys
import zipfile

with zipfile.ZipFile(sys.argv[1]) as save:
    entities = json.loads(save.read("world.json"))["Entities"]
with Path(__file__).with_name("pines.csv").open("w") as output:
    writer = csv.writer(output, lineterminator="\n")
    writer.writerow(["stand", "x", "y", "growth", "dead"])
    for name, left, bottom, level in [("connected",17,1,4), ("patch",35,3,3)]:
        rows = []
        for entity in entities:
            if entity["Template"] != "Pine":
                continue
            parts = entity["Components"]
            c = parts["BlockObject"]["Coordinates"]
            x, y = c["X"]-left+1, c["Y"]-bottom+1
            if c["Z"] != level or not (1 <= x <= 14 and 1 <= y <= 6):
                continue
            growth = parts["Growable"]["GrowthProgress"] if "Growable" in parts else 1
            dead = parts.get("LivingNaturalResource", {}).get("IsDead", False)
            rows.append((name,x,y,growth,int(dead)))
        assert len(rows) == (47 if name == "connected" else 59)
        writer.writerows(sorted(rows))
