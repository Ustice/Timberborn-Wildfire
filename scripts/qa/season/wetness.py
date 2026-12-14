"""Compare suppression rules using the same deliveries as a prepared Folktails district."""
from dataclasses import dataclass
from pathlib import Path
import sys

from bucket import BUNDLE, frames, inputs
from check import CELLS, Reading, check_archive, digest, require
from delivery import apply_frame, coordinates
from district import district
from incident import PINE


# Use the first minute around the deliveries. The live colony continues
# harvesting and drying, and the smoke/heat front eventually reaches those edits.
LAST = 60


def compare_live(parent, folder, *, full_fire_check=True):
    actual = [0] * CELLS
    excluded = set()
    heat_difference = None
    fire_difference = None
    with (parent/"fire-cells.bin").open("rb") as trace:
        for step, replay in enumerate(frames(folder/"recorded.bin")):
            apply_frame(trace, actual, PINE.hit + step)
            for i, (a, b) in enumerate(zip(actual, replay)):
                if a == b:
                    continue
                if (a ^ b) & 0xe00f:
                    require(not full_fire_check and step > LAST, f"Fuel or flame mismatch at {step}/{i}")
                    if fire_difference is None:
                        fire_difference = (step, i)
                if (a ^ b) & 0xf0 and heat_difference is None:
                    heat_difference = step
                if step <= LAST:
                    require(not (a ^ b) & ~0x1c00, f"Unexpected change at {step}/{i}")
                    excluded.add(i)
    print("First fuel or flame difference", fire_difference, "first heat difference", heat_difference,
          "comparison through", LAST, "cold edits", len(excluded))
    return excluded


@dataclass(frozen=True)
class Outcome:
    landed: list[tuple[int, int, int]]
    first_spread: int | None
    peak: int
    columns: int
    burning_steps: int
    spent: int
    remaining: int


def measure(name, folder, initial, plan, excluded):
    hits = [tuple(map(int, row.split())) for row in (folder/f"{name}.hits").read_text().splitlines()]
    previous = None
    expected = []
    fire = []
    landed = []
    touched = set()
    for step, cells in enumerate(frames(folder/f"{name}.bin")):
        if step > LAST:
            continue
        if step == 0:
            require(cells == initial, "Different starting field")
        require(not any(cells[i] & 0xe0f0 for i in excluded), "Missing settlement input near heat")
        if step in plan and name != "dry":
            point = plan[step]
            if previous[point] >> 13:
                expected.append((step, point))
                require((cells[point] >> 10) & 3, "No moisture after pour")
                landed.append((step, cells[point] >> 13, (cells[point] >> 4) & 15))
        burning = [i for i, word in enumerate(cells) if word >> 13]
        fire.append(len(burning))
        touched.update(i % 2500 for i in burning)
        previous = cells
    require(hits == expected, "Delivery skipped a burning cell or targeted a cold one")
    if name == "recorded":
        require(hits == list(plan.items()), "Recorded trips no longer correspond to fire steps")
    consumed = sum((a & 15) - (b & 15) for a, b in zip(initial, previous))
    first = next((step for step, count in enumerate(fire) if count > 1), None)
    return Outcome(landed, first, max(fire), len(touched), sum(fire), consumed, fire[-1])


def prepared_replay(action, parent, folder, *, full_fire_check=True):
    require(action in ("prepare", "audit") and (parent/"pond").read_text() in ("path", "crossing"),
            "Wrong preparation")
    study = district(parent, "prepared")
    plan = {step: coordinates(point) for step, point in study.pours}
    require(plan and len(plan) == len(study.pours) and 0 < min(plan) <= max(plan) <= LAST, "Expected separate early pours")
    inputs(parent, folder, plan, action == "prepare", PINE.checkpoints[0])
    if action == "prepare":
        return plan, set()
    check_archive(folder)
    require(digest(parent/BUNDLE) == digest(folder/BUNDLE), "Changed compute shader")
    log = (folder/"game.log").read_text()
    require("BUCKET finished" in log and "SEASON failed" not in log and "Exception:" not in log,
            "Incomplete GPU comparison")
    return plan, compare_live(parent, folder, full_fire_check=full_fire_check)


def run(action, parent, folder):
    plan, excluded = prepared_replay(action, parent, folder)
    if action == "prepare":
        (folder/"wetness").touch(exist_ok=False)
        return
    initial = Reading(parent/PINE.checkpoints[0]).cells
    for name in ("recorded", "dry", "wet-2", "cool-2", "wet-4", "cool-4", "wet-7", "cool-7"):
        print(name, measure(name, folder, initial, plan, excluded))
    if "BUCKET penalty=2 " in (folder/"game.log").read_text():
        require(digest(folder/"recorded.bin") == digest(folder/"wet-2.bin"), "Repeated control changed")


if __name__ == "__main__":
    run(sys.argv[1], Path(sys.argv[2]), Path(sys.argv[3]))
