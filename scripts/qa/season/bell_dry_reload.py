"""Trace a saved shore bucket back to storage and its carrier back to production."""
import json
from pathlib import Path
import re
import sys

from bell_backup import verify_water
from bell_crew import check_reloaded_crew
from bell_resume import START, crew, rejoin, restored_warning
from check import check_player, require
from district import duties


def check_work(rows, returning, production, *, opening_phase="ApproachingFire"):
    """Require the loaded volunteer to finish recovery before producing at the original shop."""
    released = {}
    states = {}
    for tick, actor, phase, loaded, owned, bound, point, *_ in rows:
        if actor not in returning:
            continue
        if actor not in states:
            require(phase == opening_phase and loaded == owned == bound == "True", "Missing saved delivery")
        if actor not in released:
            require(phase not in ("FetchingWater", "AwaitingCredit"), "Refilled an opening bucket")
            if loaded == "False":
                require(states[actor] == "Returning" and point == "-" and bound == "False",
                        "Expected the saved bucket to come back unused")
                released[actor] = int(tick)
        states[actor] = phase

    require(released.keys() == returning.keys(), "Unfinished opening return")
    require(production, "No saved carrier resumed production")
    seen = set()
    for stamp, actor, employer in production:
        tick = int(stamp)
        require(actor not in seen and returning.get(actor) == employer, "Different employer or repeated production")
        latest = next((row for row in reversed(rows) if row[1] == actor and int(row[0]) <= tick), None)
        require(tick >= released[actor] and latest and latest[2:6] == ("Idle", "False", "False", "False"),
                "Production during bucket duty")
        seen.add(actor)
        print("Unused bucket released at", released[actor], "production observed at", tick)


def check_panel(log):
    panels = re.findall(r"^BELL_PANEL age=\d+ update=\d+ text=(.*)$", log, re.M)
    expected = ("1 fetching · 2 delivering", "Fetching 1 · Delivering 2 · Returning 0")
    require(panels and panels[0].split(" / ")[0] in expected,
            "The opening panel lost the saved bucket assignments")
    smoke = "Smoke blocked a throwing spot."
    recall = ("All 3 volunteers are returning with water.", "All 3 volunteers are returning (3 with water).")
    retreat = next((i for i, text in enumerate(panels)
                    if any(label in text for label in recall) and smoke in text), None)
    require(retreat is not None, "The bell did not explain the smoke retreat")
    # A replacement can set out before the last unused bucket reaches storage.
    # Check the first fetching-only crew, when no return can explain the smoke.
    def fetching_only(text):
        status = text.split(" / ", 1)[0]
        return status in ("2 fetching", "3 fetching") or "collecting water at the shore" in status.lower()

    fresh = next((text for text in panels[retreat + 1:] if fetching_only(text)), None)
    require(fresh and smoke not in fresh, "Missing new pickup or stale smoke warning")


def audit(folder, source):
    require((source.parent / "bell-backup").read_text() == "dry-off" and
            (folder / "bell-backup").read_text() == "resume-dry", "Wrong crossing")
    require(check_player(source.parent) == check_player(folder), "Changed player package on reload")
    _, opening, _, log = rejoin(folder, source)
    version = json.loads((folder / "probe/manifest.json").read_text())["Version"]
    if tuple(map(int, version.split("."))) >= (0, 1, 0, 92):
        restored_warning(log, START, opening.cells)
    check_panel(log)
    saved = crew(source)
    require(saved == crew(opening.path), "Saved crew, intake, bucket, consent or return plan changed")
    returning = {actor: trip["Donor"].replace("-", "") for actor, (trip, _, goods) in saved[0].items() if goods}
    require(len(returning) == 2, "Expected two full buckets at step ten")
    saves = [f"fire-{START+step}.timber" for step in (0, 10, 40, 100, 200, 350)] + ["end.timber"]
    flow = verify_water(folder, source, "resume-dry", saves, saved_shore=returning)
    require(all(flow.deposits[actor] for actor in returning) and flow.throws and not flow.carried,
            "Missing deposits, paid throws or empty packs at dawn")
    production = re.findall(r"^BELL_PRODUCING tick=(\d+) actor=([0-9a-f]{32}) employer=([0-9a-f]{32})$", log, re.M)
    rows = duties(log)
    check_reloaded_crew(rows, START, saved[0])
    check_work(rows, returning, production)
    print("Saved buckets", len(flow.opening), "throws", sum(flow.throws.values()), "deposits", sum(flow.deposits.values()))


if __name__ == "__main__":
    audit(*map(Path, sys.argv[1:]))
