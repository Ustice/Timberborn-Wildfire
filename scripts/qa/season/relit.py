"""Resume an Iron Teeth Warden walking back to an oak that keeps reigniting."""
import re
import sys
from pathlib import Path

from check import Reading, check_archive, digest, require
from grove import SITES, cargo, reserve, timing
from ironfire import audit_day
from plume import contaminated, dead
from repeat import BUNDLE, trial_copy
from windshift import check_preview, world
from warden_sprays import committed_ticks, receipts

START = 637


def shots(log, worker):
    orders = receipts(log)
    ticks = committed_ticks(log)
    require(len(orders) == len(ticks) and
            all(actor == worker and phase == "Returning" and kind == "Water" for actor, phase, _, kind in orders),
            "Expected single water discharges by the same Warden")
    return [(t, int(s[2])) for t, s in zip(ticks, orders)]


def parent(previous):
    check_archive(previous)
    source = previous / f"fire-{START}.timber"
    require(timing(previous) == 3 and (previous / "tainted-oaks").is_file(), "Expected normal tainted grove")
    state = Reading(source, 128)
    require(state.tick == START and state.time == 216*768 + 192 and
            tuple(i for i, word in enumerate(state.cells) if word >> 13) == SITES[1:], "Wrong fire")
    (worker, trip), = [(actor, trip) for actor, (trip, goods) in cargo(source).items()
                       if goods == [{"Good": "Water", "Amount": 1}]]
    require(reserve(source, 5) == 1 and trip["Phase"] == 2 and trip["Cell"] == SITES[-1], "Wrong trip")
    original = shots((previous / "game.log").read_text(), worker)
    require([c for t, c in original if t <= START][-2:] == [SITES[-1]] * 2, "No repeated shots")
    return source, worker


def audit(folder, previous):
    check_archive(folder)
    source, worker = parent(previous)
    require(digest(trial_copy(folder)) == digest(source) and digest(folder / BUNDLE) == digest(previous / BUNDLE),
            "Changed save or shader")
    require(cargo(folder / "opening.timber") == cargo(source), "Changed trip")
    log, frames = audit_day(folder, source, 216, 3, START, START)
    require("GROVE tick=" not in log and "wildfire_natural_ignition_result" not in log, "Unexpected ignition")
    applied = shots(log, worker)
    require(applied and applied[0][1] == SITES[-1], "Lost the saved target")
    print("Water applied", applied, "last sampled flame", max(t for t, v in frames.items() if v[0]))
    choices = re.findall(r"^wildfire_warden_neighbour revision=(\d+) cell=(\d+)$", log, re.M)
    finish = Reading(folder / "end.timber", 128)
    require(not any(w >> 13 for w in finish.cells), "Fire remained at dawn")
    print("Dawn fuel", [finish.cells[i] & 15 for i in SITES], "reserve", reserve(folder / "end.timber", 5))
    return applied, [(START + int(t), int(c)) for t, c in choices], log


def losses(file, cohort):
    saved = {e["Id"]: e["Components"] for e in world(file)["Entities"] if e["Id"] in cohort}
    require(saved.keys() == cohort.keys(), "Cannot infer survival of a missing plant")
    for kind in ("Kohlrabi", "Trees"):
        plants = [v for k, v in saved.items() if cohort[k][0] == kind]
        print(file.stem, kind, "contaminated", sum(contaminated(p) > 0 for p in plants),
              "dead", sum(dead(p) for p in plants))


def compare(before, after, previous):
    control, _, original = audit(before, previous)
    replay, choices, log = audit(after, previous)
    require(control[0] == replay[0] and len(control) >= 2 and control[1][1] == SITES[-1],
            "Control did not repeat the same shot")
    require(choices and len(replay) >= 2, "Missing stage trace or neighbour discharge")
    decision, neighbour = choices[0]
    require(replay[0][0] < decision < replay[1][0] and neighbour == replay[1][1] == SITES[-2],
            "Neighbour did not receive the second discharge")
    # Compare the saved field while the Warden is walking to the second shot.
    old, new = (Reading(folder / "fire-647.timber", 128) for folder in (before, after))
    require(decision <= new.tick < min(control[1][0], replay[1][0]) and old.phase == new.phase and
            old.cells == new.cells and old.air == new.air and old.water == new.water and
            all(new.cells[i] >> 13 for i in SITES[-2:]), "Different fire before second discharge")
    for trace in (original, log):
        relit = re.findall(rf" tick=(\d+) fire_started=1 .*?focus_cell_index={SITES[-1]} ", trace)
        require(any(replay[0][0] < int(t) <= decision for t in relit), "No re-ignition before the decision")
    print("Same first spray, then chose", neighbour, "at", decision, "and sprayed at", replay[1][0])
    cohort = check_preview(previous)
    losses(previous / "fire-637.timber", cohort)
    for label, folder in (("control", before), ("replay", after)):
        print(label)
        losses(folder / "fire-837.timber", cohort)


if __name__ == "__main__":
    {"parent": parent, "audit": audit, "compare": compare}[sys.argv[1]](*map(Path, sys.argv[2:]))
