"""Cold-reload experiment. Allow Timberborn to roll the wind before the pending spark."""
import math
import sys
from copy import copy
from zipfile import ZipFile

from snapshot import ROOT, Snapshot, require, steady_clock


def reviewed(snapshot, root, *, remaining=None):
    site = f"{snapshot.trees[root]}/{root}"
    if snapshot.order == site:
        return False  # Historical fixture, no wind recorded.
    fields = (snapshot.order or "").split("/")
    if remaining is not None:
        require(0 <= remaining <= 4, "Invalid remaining smoke steps")
        require(fields[5:] == ([str(remaining)] if remaining else []), "Wrong smoke countdown")
        fields = fields[:5]
    elif len(fields) == 6 and fields[-1] in ("smoke", "5"):
        fields.pop()
    require(len(fields) == 5 and "/".join(fields[:2]) == site, "Wrong owner or ignition point")
    x, y, strength = map(float, fields[2:])
    direction = snapshot.wind["WindDirection"]
    length = math.hypot(direction["X"], direction["Y"])
    require(length > 0 and abs(x - direction["X"] / length) < 1e-5 and
            abs(y + direction["Y"] / length) < 1e-5 and
            abs(strength - snapshot.wind["WindStrength"]) < 1e-5, "Wrong reviewed wind")
    return True


def change(source, destination, create=False):
    before, after = b'"NextWindChangeTime":7.0}', b'"NextWindChangeTime":0.0}'
    with ZipFile(source) as archive:
        world = archive.read("world.json")
        require(world.count(before) == 1, "Expected the held native wind")
        edited = world.replace(before, after)
        if create:
            with ZipFile(destination, "x") as output:
                for entry in archive.infolist():
                    data = edited if entry.filename == "world.json" else archive.read(entry)
                    output.writestr(copy(entry), data)
        with ZipFile(destination) as result:
            require(archive.namelist() == result.namelist(), "Changed archive entries")
            for name in archive.namelist():
                expected = edited if name == "world.json" else archive.read(name)
                require(result.read(name) == expected, "Changed more than the wind schedule")


def check_reload(anchor, before, paused, *, mid_smoke):
    require(anchor.tick == 1887 and reviewed(anchor, ROOT), "Expected the reviewed four-pine order")
    steady_clock(anchor, before)
    if mid_smoke:
        require(anchor.order.endswith("/5") and before.order == anchor.order.removesuffix("/5") + "/3" and
                before.tick == anchor.tick + 2 and before.smoke == 1 and reviewed(before, ROOT, remaining=3),
                "Expected two committed smoke steps")
    else:
        require(not before.smoke, "Expected a clear grove before the first smoke step")
    require(not before.burning and not paused.burning and
            (paused.tick, paused.phase, paused.native_tick) == (before.tick, before.phase, before.native_tick) and
            paused.order == before.order and paused.trees[ROOT] == before.trees[ROOT] and
            paused.cells == before.cells and paused.transport == before.transport and
            paused.wind == dict(before.wind, NextWindChangeTime=0), "Wrong paused state after reload")


def check_shift(folder, parent, queued, first, end, log):
    mode = (folder / "roll-wind").read_text()
    require(mode in ("1", "step-2"), "Unknown wind checkpoint")
    source = parent / ("step-2.timber" if mode == "step-2" else "queued.timber")
    change(source, folder / "copy" / (folder.name + ".timber"))
    anchor = Snapshot(parent / "queued.timber")
    before = Snapshot(source) if mode == "step-2" else anchor
    check_reload(anchor, before, queued, mid_smoke=mode == "step-2")
    require(first.wind["WindDirection"] != queued.wind["WindDirection"] and
            first.wind["NextWindChangeTime"] > 0, "Native wind did not change before the first step")
    readings = [line for line in log.splitlines() if line.startswith("BURN step=")]
    expected = [f"BURN step={step} base=False middle=False top=False keeper=False dead=False active="
                for step in range(121)]
    require("BURN review" not in log and readings == expected, "Unexpected review, flame, response or missing step")
    for age, sample in [(1, first), (120, end)]:
        steady_clock(anchor, sample)
        require(sample.tick == queued.tick + age and not sample.order and not sample.burning,
                "Stale burn remained or lit")
        # Existing smoke can travel after cancellation. No new source may grow it.
        require(sample.smoke <= queued.smoke and (age == 1 or not sample.smoke),
                "Smoke grew or failed to clear after cancellation")
        for tree in (21022, 21023, 21122, 21123):
            require(sample.trees[tree] == queued.trees[tree] and sample.fuel(tree) == queued.fuel(tree) and
                    tree not in sample.dead, "Unexpected pine loss")
    print("Wind before spark", queued.wind, "first step", first.wind)
    print("Pending order expired. Four pines kept all their fuel through step 120.")


if __name__ == "__main__":
    change(*sys.argv[1:], create=True)
