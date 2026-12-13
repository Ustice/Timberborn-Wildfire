"""Check Warden arrival at the two building tiles in the day 216 grove."""
import re
import sys
from pathlib import Path

from check import digest, require
from grove import audit, STOCK_DAWN
from windshift import check_preview, follow


def compare(before, after, dawn):
    require(digest(dawn) == STOCK_DAWN, "Expected the day 216 stock import")
    for folder in before, after:
        audit(folder, dawn)
    check_preview(before)
    replay = check_preview(after)
    copies = [digest(f / "copy" / (f.name + ".timber")) for f in (before, after)]
    require(copies[0] == copies[1], "Different native inputs")
    shader = "probe/ComputeShaders/wildfire_compute_mac"
    require(digest(before / shader) == digest(after / shader), "Different smoke transport")
    original = (before / "game.log").read_text()
    blocked = re.findall(r"^wildfire_warden_approach_interrupted cell=(\d+) status=Success "
                         r"destination=(\(.+?\)) position=(\(.+?\))$", original, re.M)
    require({cell for cell, _, _ in blocked} == {"269119", "269249"}, "Expected both interrupted approaches")
    log = (after / "game.log").read_text()
    require("wildfire_warden_approach_interrupted" not in log, "Interrupted on replay")
    positions = {}
    applied = []
    offsets = set()
    for line in log.splitlines():
        sample = re.fullmatch(r"SPRAY_POSITION tick=(\d+) cell=(\d+) approach=(\(.+?\)) "
                              r"physical=(\(.+?\)) access=(\(.+?\))", line)
        if sample:
            tick, cell, approach, physical, access = sample.groups()
            require(approach == physical, "Expected the exact physical tile in this trial")
            positions[cell] = (tick, approach, access)
        receipt = re.fullmatch(r'wildfire_warden beaver=\S+ phase=Returning cell=(\d+) status="Water applied"', line)
        if receipt:
            cell = receipt[1]
            require(cell in positions, "No physical observation before spray")
            tick, approach, access = positions.pop(cell)
            if approach != access:
                offsets.add((cell, approach, access))
            applied.append(cell)
            print("Before spray", tick, cell, "physical", approach, "access", access)
    require(offsets == set(blocked), "Did not reproduce every entrance offset at application")
    print(len(blocked), "old interruptions, zero on replay,", len(applied), "confirmed applications")
    follow(after, replay)


if __name__ == "__main__":
    compare(*map(Path, sys.argv[1:]))
