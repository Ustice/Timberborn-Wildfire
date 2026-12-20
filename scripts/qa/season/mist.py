import sys
from pathlib import Path
from zipfile import ZipFile

trial = Path(sys.argv[1])
name = "paid" if (trial / "mist").read_text() == "street" else "after"
with ZipFile(trial / (name + ".timber")) as save:
    assert save.testzip() is None
    world = save.read("world.json")
    assert b"Wildfire.MistTower.Folktails" in world and b"Wildfire.MistTower" in world
print("MIST verified", name)
