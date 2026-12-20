"""Require identical saved ground heat and camera captures before judging a look."""
from base64 import b64decode
import json
from pathlib import Path
import sys
from zipfile import ZipFile


def marks(path):
    with ZipFile(path) as game:
        singletons = json.loads(game.read("world.json"))["Singletons"]
    return b64decode(singletons["WildfireRuntime"]["GroundScorchV1"]), singletons["DayNightCycle"]


folder = Path(sys.argv[1])
original = marks(Path(sys.argv[2]))
assert len(original[0]) == 4 + 522 * 5
assert marks(folder / "restored.timber") == original
for name in ("street", "below", "near"):
    assert (folder / (name + ".png")).stat().st_size > 10000
print("Matched 522 heat marks and time of day")
