"""Check native payment and cloud lifetime independently from the live observer."""
import json
import sys
from pathlib import Path
from zipfile import ZipFile


def tower_state(path):
    with ZipFile(path) as save:
        world = json.loads(save.read("world.json"))
    tower, = (e["Components"] for e in world["Entities"] if e["Template"] == "Wildfire.MistTower.Folktails")
    stock = tower["Inventory:Wildfire.MistWater"]["Storage"]["Goods"]
    water = sum(item["Amount"] for item in stock if item["Good"] == "Water")
    return water, tower["Wildfire.MistTower"]["Droplets"], tower["Wildfire.MistTower"]["Reserve"]


trial = Path(sys.argv[1])
mode = (trial / "mist").read_text()
street = mode in ("street", "reserve")
name = "paid" if street else "after" if mode == "reload" else "final"
water, droplets, reserve = tower_state(trial / (name + ".timber"))
if street:
    assert reserve == (40 if mode == "reserve" else 0)
    assert water == 3 and droplets >> 12 == 2, (water, droplets)
elif mode == "reload":
    previous, charge, prior_reserve = tower_state(Path(sys.argv[2]))
    assert reserve == prior_reserve
    assert water == previous and charge and not droplets, (previous, charge, water, droplets)
else:
    assert tower_state(Path(sys.argv[2])) == (3, 0, reserve)
    assert (water, droplets) == (3 - int(mode == "limited"), 0)
print("MIST verified", name, water, droplets)
