"""Export aggregate counts for the four pines. No save contents, entity IDs or logs."""
import contextlib
import json
import sys
from pathlib import Path

from check import audit
from snapshot import Snapshot, require, steady_clock

GROVE = (21022, 21023, 21122, 21123)


def frame(folder, step, queued):
    name = "after" if step == 120 else f"step-{step}"
    state = Snapshot(folder / (name + ".timber"))
    steady_clock(queued, state)
    require(state.tick == queued.tick + step, "Unexpected fire checkpoint")
    require(all(queued.trees[i] == state.trees[i] for i in GROVE), "Grove changed")
    layers = []
    for height in (2, 1, 0):
        cells = [state.cells[base + 5000*height] for base in GROVE]
        layers.append(dict(fuel=sum(c & 15 for c in cells),
                           wet=sum(bool(c & 0xc00) for c in cells),
                           lit=sum(bool(c >> 13) for c in cells)))
    return dict(layers=layers, alive=sum(i not in state.dead for i in GROVE),
                flooded=sum(state.flood_stress.get(i, 0) > 0 for i in GROVE))


def trace(folder, release, pulse=False):
    marker = folder / "release"
    require((marker.read_text() if marker.exists() else "") == release and
            (folder / "burn").read_text() == "allow" and (folder / "fixed").exists() and
            not (folder / "polluted").exists() and (folder / "pulse").exists() == pulse, "Unexpected setup")
    with contextlib.redirect_stdout(sys.stderr):
        audit(folder)
    queued = Snapshot(folder / "queued.timber")
    return {step: frame(folder, step, queued) for step in (25, 45, 58, 80, 120)}


if __name__ == "__main__":
    _, dry, early, late, small = sys.argv
    data = dict(dry=trace(Path(dry), ""), early=trace(Path(early), "5"),
                late=trace(Path(late), "25"), pulse=trace(Path(small), "5", True))
    print("const flow = " + json.dumps(data, separators=(",", ":")) + ";")
