"""Cold-reload experiment. Allow Timberborn to roll the wind before the pending spark."""
import math
import sys
from copy import copy
from zipfile import ZipFile

from snapshot import Snapshot, require, steady_clock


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


def check_shift(folder, parent, queued, first, end, log):
    change(parent / "queued.timber", folder / "copy" / (folder.name + ".timber"))
    before = Snapshot(parent / "queued.timber")
    require(reviewed(before, 21023) and queued.order == before.order and
            queued.cells == before.cells and queued.transport == before.transport and
            queued.wind == dict(before.wind, NextWindChangeTime=0), "Wrong paused state after reload")
    require(first.wind["WindDirection"] != queued.wind["WindDirection"] and
            first.wind["NextWindChangeTime"] > 0, "Native wind did not change before the first step")
    readings = [line for line in log.splitlines() if line.startswith("BURN step=")]
    expected = [f"BURN step={step} base=False middle=False top=False keeper=False dead=False active="
                for step in range(121)]
    require("BURN review" not in log and readings == expected, "Unexpected review, flame, response or missing step")
    for age, sample in [(1, first), (120, end)]:
        steady_clock(queued, sample)
        require(sample.tick == queued.tick + age and not sample.order and not sample.burning,
                "Stale burn remained or lit")
        if queued.order.endswith(("/smoke", "/5")):
            require(not sample.smoke, "Cancelled burn still emitted smoke")
        for tree in (21022, 21023, 21122, 21123):
            require(sample.trees[tree] == queued.trees[tree] and sample.fuel(tree) == queued.fuel(tree) and
                    tree not in sample.dead, "Unexpected pine loss")
    print("Wind before spark", queued.wind, "first step", first.wind)
    print("Pending order expired. Four pines kept all their fuel through step 120.")


if __name__ == "__main__":
    change(*sys.argv[1:], create=True)
