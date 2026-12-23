"""Check Warden arrival at the two building tiles in the day 216 grove."""
import re
import sys
from pathlib import Path

from check import digest, require
from grove import audit, STOCK_DAWN
from windshift import check_preview, follow


def confirmed_sprays(log):
    """The grove has one Warden. Each receipt consumes the latest observed aim."""
    latest = None
    for line in log.splitlines():
        if line.startswith("WARDEN ") and not re.search(r" phase=(Applying|AwaitingApplication)\b", line):
            latest = None
        sample = re.fullmatch(r"SPRAY_POSITION tick=(\d+) cell=(\d+) approach=(\(.+?\)) "
                              r"physical=(\(.+?\)) access=(\(.+?\))", line)
        if sample:
            tick, cell, approach, physical, access = sample.groups()
            require(approach == physical, "Expected the exact physical tile in this trial")
            latest = (cell, tick, approach, access)
        receipt = re.fullmatch(r'wildfire_warden beaver=\S+ phase=Returning cell=(\d+) status="Water applied"', line)
        if receipt:
            require(latest is not None and latest[0] == receipt[1], "No physical observation before spray")
            cell, tick, approach, access = latest
            latest = None
            yield int(cell), int(tick), approach, access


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
    offsets = set()
    applied = 0
    for cell, tick, approach, access in confirmed_sprays(log):
        if approach != access:
            offsets.add((str(cell), approach, access))
        applied += 1
        print("Before spray", tick, cell, "physical", approach, "access", access)
    require(offsets == set(blocked), "Did not reproduce every entrance offset at application")
    print(len(blocked), "old interruptions, zero on replay,", applied, "confirmed applications")
    follow(after, replay)


if __name__ == "__main__":
    compare(*map(Path, sys.argv[1:]))
