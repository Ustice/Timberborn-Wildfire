"""Verify that an ordinary native connection alone drives the gate."""
import re

from snapshot import ROOT, OUTLET, Snapshot, require, steady_clock


def check_sensor(folder, log, grove, queued, end):
    wired = (folder / "gate").read_text() == "sensor"
    signals = re.findall(r"^BURN sensor=(\d+) heat=(\d+) mode=Greater threshold=4 signal=(On|Off) "
                         r"wired=(True|False) input=(True|False)$", log, re.M)
    water = re.findall(r"^BURN gate=(\d+) height=1 pond=(\S+) outlet=\S+ tree=(\S+) wet=(\w+)$", log, re.M)
    for track in (signals, water):
        require([int(row[0]) for row in track] == list(range(121)), "Incomplete sensor or manual gate override")
    for step, heat, signal, connected, received in signals:
        require(0 <= int(heat) <= 15 and (signal == "On") == (int(heat) > 4), f"Bad comparison at {step}")
        require(connected == str(wired) and received == str(wired and signal == "On"), f"Bad circuit at {step}")
    require([int(r[1]) for r in signals[:3]] == [0, 0, 13] and signals[3][2] == "Off", "Missing initial pulse")
    require(all(float(r[2]) == 0 for r in water[:3]), "Unexpected water before the signal")
    source = queued.sensor[0]
    structures = queued.gate[0]
    for step in (0, 1, 2, 3, 4, 7, 10, 15, 25, 45, 58, 80, 120):
        name = {0: "queued", 1: "first", 120: "after"}.get(step, f"gate-{step}" if step < 25 else f"step-{step}")
        state = Snapshot(folder / (name + ".timber"))
        steady_clock(queued, state)
        require(state.tick == queued.tick + step and state.gate[0] == structures, "Clock or gate changed")
        require(state.sensor == (source, signals[step][2], source if wired else None, int(signals[step][1])),
                f"Sensor settings, connection or output changed at {step}")
        if step == 1:
            require((state.cells[ROOT] >> 4) & 15 == 13, "Unexpected heat at ignition")
        if step == 4 and wired:
            require(.4 < state.gate[1] < .5 and 0 < state.gate[2] < .02 and
                    state.cells[ROOT] & 0xc00 and not state.burning, "Missing wet base or suppression")
    lost = queued.wood(grove) - end.wood(grove)
    require(not end.burning and all(end.trees[i] == queued.trees[i] for i in grove), "Unexpected pine replacement")
    deaths = {i for i in end.dead if i not in queued.dead or end.trees[i] != queued.trees[i]}
    if wired:
        require([int(r[0]) for r in signals if r[2] == "On"] == [2] and water[3][3] == "True",
                "Expected a single pulse followed by water at the root")
        require(not deaths and not lost and end.fuel(OUTLET) == (3, 3, 3) and .37 < end.gate[1] < .4
                and not end.gate[2], "Unexpected losses or drainage after pulse")
    else:
        require(all(float(r[2]) == 0 for r in water) and end.gate[1] > .8
                and deaths == grove and lost == queued.wood(grove) and not sum(end.fuel(OUTLET)), "Expected dry losses")
    print("Wired" if wired else "Unwired", "pond", end.gate[1], "fuel lost", lost, "deaths", len(deaths))


def resume_sensor(folder, control, log):
    source = control / "gate-2.timber"
    require((folder / "continue").read_text() == "gate-2" and "BURN review" not in log and
            source.read_bytes() == (folder / "copy" / (folder.name + ".timber")).read_bytes(),
            "Expected the saved signal without another review")
    require("BURN sensor=23 " in log and "BURN finished" in log, "Incomplete pulse replay")
    start = Snapshot(source)
    paused = Snapshot(folder / "queued.timber")
    require(start.sensor == paused.sensor == (start.sensor[0], "On", start.sensor[0], 13)
            and start.gate == paused.gate and start.cells == paused.cells and start.transport == paused.transport,
            "Active sensor, gate or field changed on paused load")
    require("BURN sensor=0 heat=13 mode=Greater threshold=4 signal=On wired=True input=True" in log,
            "Gate lost its input on reload")
    for current, reference in (("first", "gate-3"), ("continued-2", "gate-4"), ("continued-5", "gate-7"),
                               ("continued-13", "gate-15"), ("step-23", "step-25")):
        a = Snapshot(folder / (current + ".timber"))
        b = Snapshot(control / (reference + ".timber"))
        require(a.tick == b.tick and a.native_tick == b.native_tick and a.phase == b.phase and
                a.sensor == b.sensor and a.transport == b.transport and a.gate[0] == b.gate[0] and
                max(abs(x-y) for x, y in zip(a.gate[1:], b.gate[1:])) < 1e-6,
                f"Signal, water, transport or clock changed at {reference}")
        # A new pine elsewhere can be born on a different host tick after load.
        # Report it, and only exempt that plant's cold fuel from exact comparison.
        births = a.plants.items() ^ b.plants.items()
        allowed = {i + dz for i, kind in births if kind == "Pine" and abs(i % 100 - 23) > 5
                   for dz in (0, 5000, 10000)}
        differences = [i for i, (x, y) in enumerate(zip(a.cells, b.cells)) if x != y]
        require(all(i in allowed and not (a.cells[i] | b.cells[i]) & 0xe0f0 for i in differences),
                f"Unexpected packed fire change at {reference}")
        if differences:
            print(reference, "cold native plant differences", births)
    print("Restored active signal. Heat, flame, transport and local fuel matched at 3, 4, 7, 15 and 25.")
