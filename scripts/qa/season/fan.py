"""Confirm saved shaft state independently from runtime readings."""
import json
from pathlib import Path
import sys
from zipfile import ZipFile


def fraction(path):
    with ZipFile(path) as save:
        world = json.loads(save.read("world.json"))
    fan, = (e["Components"] for e in world["Entities"] if e["Template"] == "Wildfire.SmokeFan.IronTeeth")
    return fan["Wildfire.SmokeFan"]["Fraction"]


trial = Path(sys.argv[1])
mode = (trial / "fan").read_text()
state = fraction(trial / ("ready.timber" if mode == "wheel" else "after.timber"))
assert 0 <= state < 1000
if mode == "stop":
    assert state == fraction(Path(sys.argv[2]))
print("FAN verified", mode, state)
