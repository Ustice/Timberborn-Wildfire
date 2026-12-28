"""Resume the Grease Factory settlement as an oak spends its last fuel band."""
import re
import sys
from pathlib import Path

from check import Reading, check_archive, digest, require
from deck import world
from grove import SITES, cargo, reserve, timing
from incident import totals
from ironfire import audit_day
from repeat import BUNDLE, trial_copy
from timber import timber_snapshot
from warden_sprays import receipts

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


def oaks(save):
    _, entities = world(save)
    result = {}
    for key, entity in entities.items():
        if entity["Template"] != "Oak":
            continue
        position = entity["Components"]["BlockObject"]["Coordinates"]
        cell = position["X"] + 128 * (position["Y"] + 128 * position["Z"])
        if cell in SITES:
            require(cell not in result, "Two oaks at one root")
            result[cell] = key
    return result


def regrowth(source, opening, finish):
    # The observer reads actual cutting yield from the running game. Compare
    # the entire saved fire ledger too, including damage under spent roots.
    start = timber_snapshot(opening)
    require(start == timber_snapshot(source), "Changed fire state or standing timber at reload")
    _, _, partial, before = start
    _, trees, remaining, after = timber_snapshot(finish.path)
    require(all(before[k] == after[k] for k in before.keys() & after.keys()), "New damage after burnout")
    require(all(remaining.get(k) == logs for k, logs in partial.items() if k in trees and trees[k].enabled and not trees[k].removed),
            "Partial timber changed on a surviving tree")
    old, new = oaks(opening), oaks(finish.path)
    initial = Reading(opening, 128).cells
    replacements = 0
    for cell in old.keys() & new.keys():
        if initial[cell] & 15:
            continue
        prior, current = old[cell], new[cell]
        if prior == current:
            require(finish.cells[cell] & 15 == 0, "Spent oak refilled in place")
            continue
        require(before[prior][0] > 0 and prior not in after and current not in before and
                after[current] == (0, 0), "A replacement inherited burn damage")
        replacements += 1
        print("Replanted oak, fuel", finish.cells[cell] & 15, "standing logs", trees[current].logs)
    print("Replaced spent oaks", replacements, "partial logs at reload", sum(partial.values()))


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
    regrowth(source, opening, finish)


if __name__ == "__main__":
    {"audit": audit, "parent": parent}[sys.argv[1]](*map(Path, sys.argv[2:]))
