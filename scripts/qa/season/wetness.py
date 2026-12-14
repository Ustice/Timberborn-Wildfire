"""Compare suppression rules using the same deliveries as a prepared Folktails district."""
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


def compare_live(parent, folder):
    actual = [0] * CELLS
    excluded = set()
    heat_difference = None
    with (parent/"fire-cells.bin").open("rb") as trace:
        for step, replay in enumerate(frames(folder/"recorded.bin")):
            apply_frame(trace, actual, PINE.hit + step)
            for i, (a, b) in enumerate(zip(actual, replay)):
                if a == b:
                    continue
                # Require every fuel and flame band to agree for all 122 frames.
                require(not (a ^ b) & 0xe00f, f"Fuel or flame mismatch at {step}/{i}")
                if (a ^ b) & 0xf0 and heat_difference is None:
                    heat_difference = step
                if step <= LAST:
                    require(not (a ^ b) & ~0x1c00, f"Unexpected change at {step}/{i}")
                    excluded.add(i)
    print("First heat difference", heat_difference, "comparison through", LAST, "cold edits", len(excluded))
    return excluded


def inspect(name, folder, initial, plan, excluded):
    hits = [tuple(map(int, row.split())) for row in (folder/f"{name}.hits").read_text().splitlines()]
    previous = None
    expected = []
    fire = []
    landed = []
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
        fire.append(sum(1 for word in cells if word >> 13))
        previous = cells
    require(hits == expected, "Delivery skipped a burning cell or targeted a cold one")
    if name == "recorded":
        require(hits == list(plan.items()), "Recorded trips no longer correspond to fire steps")
    consumed = sum((a & 15) - (b & 15) for a, b in zip(initial, previous))
    print(name, "delivery (step, remaining flame, heat)", landed, "peak", max(fire),
          "burning cell-steps", sum(fire), "fuel spent", consumed, "last", fire[-1])


def run(action, parent, folder):
    require(action in ("prepare", "audit") and (parent/"pond").read_text() == "path", "Wrong preparation")
    study = district(parent, "prepared")
    plan = {step: coordinates(point) for step, point in study.pours}
    require(plan and len(plan) == len(study.pours) and 0 < min(plan) <= max(plan) <= LAST, "Expected separate early pours")
    inputs(parent, folder, plan, action == "prepare", PINE.checkpoints[0])
    if action == "prepare":
        (folder/"wetness").touch(exist_ok=False)
        return
    check_archive(folder)
    require(digest(parent/BUNDLE) == digest(folder/BUNDLE), "Changed compute shader")
    log = (folder/"game.log").read_text()
    require("BUCKET finished" in log and "SEASON failed" not in log and "Exception:" not in log,
            "Incomplete GPU comparison")
    excluded = compare_live(parent, folder)
    initial = Reading(parent/PINE.checkpoints[0]).cells
    for name in ("recorded", "dry", "wet-2", "cool-2", "wet-4", "cool-4", "wet-7", "cool-7"):
        inspect(name, folder, initial, plan, excluded)
    if "BUCKET penalty=2 " in log:
        require(digest(folder/"recorded.bin") == digest(folder/"wet-2.bin"), "Repeated control changed")


if __name__ == "__main__":
    run(sys.argv[1], Path(sys.argv[2]), Path(sys.argv[3]))
