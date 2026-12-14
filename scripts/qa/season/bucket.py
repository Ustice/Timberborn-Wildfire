"""Replay a second call in isolated GPU buffers without advancing the settlement."""
import json
from pathlib import Path
import struct
import sys

from check import CELLS, Reading, digest, require
from delivery import apply_frame, coordinates
from district import world
from incident import PINE
from recall import SECOND, audit

FRAME = struct.Struct(f"<{CELLS}H")
BUNDLE = "probe/ComputeShaders/wildfire_compute_mac"
CALL = 22
STEPS = 144 - CALL


def source(parent):
    result, when, _ = audit(parent)
    require(when == CALL, "Expected a second call after two clear steps")
    rows = [(t - when, coordinates(pt)) for t, pt in result.pours if t >= when]
    require(rows and 0 < rows[0][0] <= 12 and rows[0][1] == SECOND and
            len(set(t for t, _ in rows)) == len(rows), "Invalid first delivery or duplicate step")
    return dict(rows)


def inputs(parent, folder, plan, prepare, checkpoint="recall.timber"):
    save = parent / checkpoint
    require(digest(save) == digest(folder / "copy" / (folder.name + ".timber")), "Wrong ignition copy")
    files = {"bucket-source": world(save)["Singletons"]["WildfireRuntime"]["Snapshot"],
             "bucket-plan": "".join(f"{t} {i}\n" for t, i in plan.items())}
    for filename, contents in files.items():
        path = folder / filename
        if prepare:
            with path.open("x") as stream:
                stream.write(contents)
        require(path.read_text() == contents, "Replay inputs changed")


def frames(path):
    with path.open("rb") as stream:
        for _ in range(STEPS):
            yield FRAME.unpack(stream.read(FRAME.size))
        require(not stream.read(1), "Unexpected replay tail")


def reference(parent, folder):
    # No cold weathering or other settlement changes are fed back. Only accept
    # wetness differences, and forbid every affected site in all hot footprints.
    actual = [0] * CELLS
    excluded = set()
    with (parent / "fire-cells.bin").open("rb") as trace:
        for age in range(CALL):
            apply_frame(trace, actual, PINE.hit + age)
        for t, cells in enumerate(frames(folder / "recorded.bin")):
            apply_frame(trace, actual, PINE.hit + CALL + t)
            for i, (a, b) in enumerate(zip(actual, cells)):
                if a != b:
                    require(((a ^ b) & ~0xc00) == 0, f"Mismatch outside moisture at {t}/{i}")
                    excluded.add(i)
        require(not trace.read(1), "Unexpected trace tail")
    print("Different cold moisture sites", len(excluded))
    return excluded


def check_hits(folder, name, plan, cells0, excluded):
    rows = [tuple(map(int, row.split())) for row in (folder / f"{name}.hits").read_text().splitlines()]
    hits = dict(rows)
    require(len(hits) == len(rows) and all(0 < t < STEPS and 0 <= i < CELLS for t, i in rows),
            "Invalid hit records")
    if name == "dry":
        require(not rows, "Unexpected control dose")
    if name.startswith("first-"):
        require(rows == [(int(name[6:]), SECOND)], "Wrong single bucket")
    series = []
    previous = None
    for t, cells in enumerate(frames(folder / f"{name}.bin")):
        if not t:
            require(cells == cells0, "Wrong starting field")
        require(not any(cells[i] & 0xe0f0 for i in excluded), "Settlement moisture entered the hot area")
        if t in hits:
            i = hits[t]
            require(previous[i] >> 13, "Water landed on a cold cell")
            if name == "recorded":
                require(plan.get(t) == i, "Changed destination")
            if name in ("near", "anywhere"):
                require(t in plan, "Changed delivery time")
                if name == "near":
                    j = plan[t]
                    require((i%50 - j%50)**2 + (i//50%50 - j//50%50)**2 <= 4 and
                            abs(i//2500 - j//2500) <= 1, "Redirect too far")
        elif t in plan and name == "recorded":
            require(not previous[plan[t]] >> 13, "Missed a hot target")
        series.append(sum(1 for value in cells if value >= 8192))
        previous = cells
    fuel = sum((x & 15) - (y & 15) for x, y in zip(cells0, previous))
    tiles = len({i % 2500 for _, i in rows})
    print(name, "hits", len(hits), "columns", tiles, "peak", max(series), "last", series[-1], "fuel", fuel)
    return dict(hits=len(hits), tiles=tiles, burning=series, fuel=fuel)


def analyze(parent, folder, plan, excluded):
    inputs(parent, folder, plan, False)
    log = (folder / "game.log").read_text()
    require("BUCKET finished" in log and "SEASON failed" not in log, "GPU run failed")
    cases = ["recorded", "dry", "near", "anywhere"] + [f"first-{t}" for t in range(1, min(plan)+1)]
    initial = Reading(parent / "recall.timber").cells
    return {case: check_hits(folder, case, plan, initial, excluded) for case in cases}


if __name__ == "__main__":
    action, parent, folder = sys.argv[1], Path(sys.argv[2]), Path(sys.argv[3])
    plan = source(parent)
    if action == "prepare":
        inputs(parent, folder, plan, True)
    elif action == "audit":
        same = digest(folder / BUNDLE) == digest(parent / BUNDLE)
        analyze(parent, folder, plan, reference(parent, folder) if same else set())
        if not same:
            print("Alternate shader only. Run compare against the original replay.")
    elif action == "compare":
        other = Path(sys.argv[4])
        require(digest(folder / BUNDLE) == digest(parent / BUNDLE) != digest(other / BUNDLE), "Wrong shader pair")
        excluded = reference(parent, folder)
        a, b = (analyze(parent, path, plan, excluded) for path in (folder, other))
        require(a["recorded"]["hits"] == len(plan), "Baseline dropped a pour")
        print(json.dumps([a, b], separators=(",", ":")))
    else:
        raise ValueError(action)
