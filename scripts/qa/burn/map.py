"""Emit only local tile categories and totals from three audited private trials."""
import contextlib
import json
import re
import sys
from pathlib import Path

from check import audit
from snapshot import Snapshot

STEPS = {1: "first", 25: "step-25", 45: "step-45", 58: "step-58", 80: "step-80", 120: "after"}
TILES = [x + 100*y for y in range(4, 20) for x in range(16, 40)]


def frame(folder, step, washed):
    state = Snapshot(folder / (STEPS[step] + ".timber"))
    if state.tick != 1887 + step:
        raise ValueError("Wrong checkpoint")
    ash, tainted = set(), set()
    for i, value in enumerate(state.transport):
        if value & 0xe00:
            ash.add(i % 5000)
            if value & 0x7000:
                tainted.add(i % 5000)
    soil = {i % 5000 for i in state.soil}
    water = {i % 5000 for i in state.water}
    pulse = {i % 5000 for i, c in state.water.items() if c >= .001}
    if (soil | ash | pulse).difference(TILES):
        raise ValueError("Extent does not cover the observations")
    # A wet tile can also have contaminated soil and settled ash.
    tiles = "".join(format(int(i in water) + 2*(i in soil) + 4*(i in pulse) +
                           8*(i in ash) + 16*(i in tainted), "x").zfill(2) for i in TILES)
    return dict(tiles=tiles, ash=state.ash(), tainted=state.tainted_ash, soil=len(soil),
                peak=round(100*state.water_peak, 6), wet=len(pulse), washed=washed)


def trace(folder, expected):
    profile = (folder / "polluted").read_text() if (folder / "polluted").exists() else ""
    if profile != expected or (folder / "burn").read_text() != "allow" or not (folder / "fixed").exists():
        raise ValueError("Expected three steady four-pine trials in order")
    with contextlib.redirect_stdout(sys.stderr):
        audit(folder)
    log = (folder / "game.log").read_text()
    receipts = re.findall(r"^BURN (?:water step=(\d+) )?automatic_washout=registered .* removed=(\d+) ", log, re.M)
    removed = {int(step or "120"): int(value) for step, value in receipts}
    return {step: frame(folder, step, removed[step]) for step in STEPS}


if __name__ == "__main__":
    _, clean, roots, whole = sys.argv
    data = {label: trace(Path(folder), source) for label, folder, source in
            [("clean", clean, ""), ("roots", roots, "roots"), ("whole", whole, "whole")]}
    print("const runoff = " + json.dumps(data, separators=(",", ":")) + ";")
