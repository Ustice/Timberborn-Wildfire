"""Verify that an ordinary native connection alone drives the gate."""
import re

from snapshot import ROOT, OUTLET, Snapshot, require, steady_clock


def circuit(log, wired, current):
    settings = "mode=GreaterOrEqual threshold=6" if current else "mode=Greater threshold=4"
    signals = re.findall(rf"^BURN sensor=(\d+) heat=(\d+) {settings} signal=(On|Off) "
                         r"wired=(True|False) input=(True|False)$", log, re.M)
    water = re.findall(r"^BURN gate=(\d+) height=1 pond=(\S+) outlet=(\S+) tree=(\S+) wet=(\w+)$", log, re.M)
    for track in (signals, water):
        require([int(row[0]) for row in track] == list(range(121)), "Incomplete sensor or manual gate override")
    for step, heat, signal, connected, received in signals:
        expected = int(heat) >= 6 if current else int(heat) > 4
        require(0 <= int(heat) <= 15 and (signal == "On") == expected, f"Bad comparison at {step}")
        require(connected == str(wired) and received == str(wired and signal == "On"), f"Bad circuit at {step}")
    trigger = 12 if current else 2
    require([int(r[1]) for r in signals[:3]] == [0, 0, 3 if current else 13], "Unexpected first heat")
    require(all(r[2] == "Off" for r in signals[:trigger]) and signals[trigger][2] == "On",
            "Unexpected first signal")
    require(all(float(r[2]) == float(r[3]) == 0 for r in water[:trigger+1]), "Flow preceded the signal")
    return signals, water


def check_sensor(folder, log, grove, queued, end):
    mode = (folder / "gate").read_text()
    wired = mode != "unwired"
    current = (folder / "tree-layers").exists()
    signals, water = circuit(log, wired, current)
    source = queued.sensor[0]
    steps = [0, 1, 2, 3, 4, 7, 10, 15, 25, 45, 58, 80, 120]
    if current:
        steps.extend([11, 12, 13, 14, 17])
    for step in sorted(steps):
        name = {0: "queued", 1: "first", 120: "after"}.get(step, f"gate-{step}" if step < 25 else f"step-{step}")
        state = Snapshot(folder / (name + ".timber"))
        steady_clock(queued, state)
        require(state.tick == queued.tick + step and state.gate[0] == queued.gate[0], "Clock or gate changed")
        require(state.sensor == (source, signals[step][2], source if wired else None, int(signals[step][1])),
                f"Sensor settings, connection or output changed at {step}")
        if step == 1:
            require((state.cells[ROOT] >> 4) & 15 == (3 if current else 13), "Unexpected heat at ignition")
        if wired and step == (13 if current else 4):
            require(0 < state.gate[2] < 1 and state.cells[ROOT] & 0xc00 and not state.burning,
                    "Missing wet base or suppression")
            if not current:
                require(.4 < state.gate[1] < .5 and state.gate[2] < .02, "Unexpected archived pulse")
    lost = queued.wood(grove) - end.wood(grove)
    require(not end.burning and all(end.trees[i] == queued.trees[i] for i in grove), "Unexpected pine replacement")
    deaths = {i for i in end.dead if i not in queued.dead or end.trees[i] != queued.trees[i]}
    if wired:
        pulses = [int(r[0]) for r in signals if r[2] == "On"]
        require(pulses == ([12, 13] if current else [2]) and water[pulses[0]+1][4] == "True",
                "Expected a single pulse followed by water at the root")
        require(not deaths and lost == int(current) and end.fuel(OUTLET) == (3, 3, 3), "Unexpected losses after pulse")
        if current and mode == "sensor":
            require(end.gate[1] == 0 and end.gate[2] > 0, "Expected the fully lowered gate to drain the pond")
        else:
            require(.37 < end.gate[1] < .4 and not end.gate[2], "Expected residual pond and dry tree")
    else:
        require(all(float(r[2]) == float(r[3]) == 0 for r in water) and end.gate[1] > .8
                and deaths == grove and lost == queued.wood(grove) and not sum(end.fuel(OUTLET)), "Expected dry losses")
    print(mode, "pond", end.gate[1], "fuel lost", lost, "deaths", len(deaths))


def resume_sensor(folder, control, log):
    modern = (control / "tree-layers").exists()
    trigger, heat = (12, 6) if modern else (2, 13)
    source = control / f"gate-{trigger}.timber"
    require((folder / "continue").read_text() == source.stem and "BURN review" not in log and
            source.read_bytes() == (folder / "copy" / (folder.name + ".timber")).read_bytes(),
            "Expected the saved signal without another review")
    require("BURN finished step=27" in log, "Incomplete pulse replay")
    start = Snapshot(source)
    paused = Snapshot(folder / "queued.timber")
    # DayNightCycle.Load truncates its own serialized fraction at some times of day.
    require(paused.native_tick in (start.native_tick, start.truncated_tick) and
            start.tick == paused.tick and start.phase == paused.phase and start.washout == paused.washout,
            "Clock or washout cursor changed on paused load")
    offset = paused.native_tick - start.native_tick
    require(start.sensor == paused.sensor == (start.sensor[0], "On", start.sensor[0], heat)
            and start.gate == paused.gate and start.cells == paused.cells and start.transport == paused.transport,
            "Active sensor, gate or field changed on paused load")
    setting = "mode=GreaterOrEqual threshold=6" if modern else "mode=Greater threshold=4"
    require(f"BURN sensor=0 heat={heat} {setting} signal=On wired=True input=True" in log,
            "Gate lost its input on reload")
    checkpoints = (13, 14, 15, 17, 25) if modern else (3, 4, 7, 15, 25)
    peak_error = 0
    for step in checkpoints:
        delta = step - trigger
        current = {1: "first", 23: "step-23"}.get(delta, f"continued-{delta}")
        reference = "step-25" if step == 25 else f"gate-{step}"
        a = Snapshot(folder / (current + ".timber"))
        b = Snapshot(control / (reference + ".timber"))
        require(a.tick == b.tick and a.native_tick == b.native_tick + offset and a.phase == b.phase and
                a.sensor == b.sensor and a.transport == b.transport and a.gate[0] == b.gate[0],
                f"Signal, gate, transport or clock changed at {reference}")
        # Native water integrates rounded save values. Require the same wet/dry
        # boundary even for depths smaller than the tolerance.
        for x, y in zip(a.gate[1:], b.gate[1:]):
            peak_error = max(peak_error, abs(x-y))
            require(bool(x) == bool(y) and abs(x-y) < (1e-5 if modern and step == 25 else 1e-6),
                    f"Native water changed at {reference}: {x} vs {y}")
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
    print("Native clock offset on load", offset, "peak depth difference", peak_error)
    print("Restored active signal. Heat, flame, transport and local fuel matched at", checkpoints)
