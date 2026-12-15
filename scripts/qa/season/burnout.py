"""Resume the Grease Factory settlement as an oak spends its last fuel band."""
import re
import sys
from pathlib import Path

from check import Reading, check_archive, digest, require
from foam import receipts
from grove import SITES, cargo, reserve, timing
from incident import totals
from ironfire import audit_day
from repeat import BUNDLE, trial_copy

DAWN = 982


def parent(folder):
    check_archive(folder)
    source = folder / "end.timber"
    state = Reading(source, 128)
    require((folder / "foam-batch").is_file() and timing(folder) == 3 and
            state.tick == DAWN and state.time == 217 * 768, "Expected factory dawn")
    flames, heat, smoke, _, index = totals(state)
    require(index in SITES and state.cells[index] & 15 == 0 and flames == 1 and heat and smoke,
            "Expected exactly one spent, still burning oak with residual heat and smoke")
    require(reserve(source, 5) == 5 and len(cargo(source)) == 1, "Expected a refilled station")
    return source


def audit(folder, previous):
    source = parent(previous)
    check_archive(folder)
    opening = folder / "opening.timber"
    require(digest(trial_copy(folder)) == digest(source) and digest(folder / BUNDLE) == digest(previous / BUNDLE),
            "Changed save or shader")
    require(cargo(opening) == cargo(source), "Changed equipment or station on reload")
    log, frames = audit_day(folder, source, 217, 3, DAWN, DAWN)
    require("GROVE tick=" not in log and not receipts(log), "Unexpected ignition order or discharge")
    phases = re.findall(r"^WARDEN tick=\d+ staff=1 stock=5 fetching=False phase=(\w+) ", log, re.M)
    require(phases and set(phases) == {"Idle"} and len(phases) == log.count("WARDEN tick=") and
            "reason=NoFire" in log, "Expected the staffed station to stay on watch")
    require(frames[DAWN] == totals(Reading(source, 128)) and all(not f[0] for t, f in frames.items() if t > DAWN),
            "Spent flame persisted or another fire started")
    finish = Reading(folder / "end.timber", 128)
    require(totals(finish)[:3] == [0, 0, 0] and reserve(finish.path, 5) == 5, "Incomplete recovery")
    for i, label in enumerate(("fire", "heat", "smoke")):
        print(label, "last positive sample", max(t for t, f in frames.items() if f[i]))
    print("Ash at next dawn", totals(finish)[3])


if __name__ == "__main__":
    {"audit": audit, "parent": parent}[sys.argv[1]](*map(Path, sys.argv[2:]))
