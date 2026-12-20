"""Check native payment and cloud lifetime independently from the live observer."""
import json
import sys
from pathlib import Path
from zipfile import ZipFile


def tower_state(path):
    with ZipFile(path) as save:
        world = json.loads(save.read("world.json"))
    tower, = (e["Components"] for e in world["Entities"] if e["Template"] == "Wildfire.MistTower.Folktails")
    if mode == "reserve":
        assert tower["Wildfire.MistTower"]["Reserve"] == 40
    stock = tower["Inventory:Wildfire.MistWater"]["Storage"]["Goods"]
    water = sum(item["Amount"] for item in stock if item["Good"] == "Water")
    return water, tower["Wildfire.MistTower"]["Droplets"]


trial = Path(sys.argv[1])
mode = (trial / "mist").read_text()
street = mode in ("street", "reserve")
name = "paid" if street else "after" if mode == "reload" else "final"
water, droplets = tower_state(trial / (name + ".timber"))
if street:
    assert water == 3 and droplets >> 12 == 2, (water, droplets)
elif mode == "reload":
    previous, charge = tower_state(Path(sys.argv[2]))
    assert water == previous and charge and not droplets, (previous, charge, water, droplets)
else:
    assert tower_state(Path(sys.argv[2])) == (3, 0)
    assert (water, droplets) == (3 - int(mode == "limited"), 0)
print("MIST verified", name, water, droplets)
