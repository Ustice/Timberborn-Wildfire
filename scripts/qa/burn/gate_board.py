"""Export only summary measurements from the five audited gate trials."""
import contextlib
import json
import sys
from pathlib import Path

from check import audit
from snapshot import OUTLET, ROOT, Snapshot, require

GROVE = (ROOT-1, ROOT, ROOT+99, ROOT+100)
MODES = ("open", "closed", "late", "half", "pulse")


def report(folder, mode):
    require((folder / "gate").read_text() == mode and (folder / "burn").read_text() == "allow",
            "Expected open, closed, late, half, pulse trial directories")
    with contextlib.redirect_stdout(sys.stderr):
        audit(folder)
    readings = {}
    for step in (4, 7, 25, 45, 58, 80, 120):
        name = f"gate-{step}" if step < 25 else f"step-{step}"
        frame = Snapshot(folder / (("after" if step == 120 else name) + ".timber"))
        structures, pond, tree = frame.gate
        readings[step] = dict(height=structures[OUTLET][1], pond=round(pond, 3), tree=round(tree, 3),
                              gate=sum(frame.fuel(OUTLET)), wood=sum(sum(frame.fuel(i)) for i in GROVE),
                              alive=sum(i not in frame.dead for i in GROVE), burning=len(frame.burning))
    return readings


if __name__ == "__main__":
    require(len(sys.argv) == 6, "Expected five private trial directories")
    data = {mode: report(Path(folder), mode) for mode, folder in zip(MODES, sys.argv[1:])}
    print("const gates = " + json.dumps(data, separators=(",", ":")) + ";")
