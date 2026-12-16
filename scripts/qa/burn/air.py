"""Two separate air signals, one depth interlock, an ordinary gate and a remote light."""
import re
from snapshot import ROOT, OUTLET, Snapshot, require, steady_clock

# Depth measured from the pond floor, native gate height while signalled.
SETTINGS = {"air-low": (.5, 0), "air-high": (1, 0), "air-sill": (.5, .5),
            "air-notch": (.5, .85), "air-early": (.8, .85)}
INSTRUMENT = "Wildfire.AirQualitySensor"
TRACE = re.compile(r"^BURN air=(\d+) smoke=([0-7])/([0-7]) taint=([0-7])/([0-7]) "
                   r"depth=(\S+) threshold=(\S+) available=(On|Off) relay=(On|Off) "
                   r"input=(True|False) lamp=(True|False)$", re.M)


def on(signal):
    return "On" if signal else "Off"


def verify_instruments(state, mode):
    def instrument(name, x, y=8, z=4):
        entry, = [e for e in state.circuit if e["Template"] == name + ".Folktails" and
                  e["Components"]["BlockObject"]["Coordinates"] == {"X": x, "Y": y, "Z": z}]
        return entry["Id"], entry["Components"]

    def meter(x, metric, comparison, threshold):
        key, obj = instrument(INSTRUMENT, x)
        data = obj[INSTRUMENT]
        smoke, taint = data["Smoke"], data["Contamination"]
        require(data["Metric"] == metric and data["Mode"] == comparison and data["Threshold"] == threshold,
                f"Changed sensor at {x}")
        require(0 <= smoke <= 7 and 0 <= taint <= 7 and (not taint or smoke), "Invalid air reading")
        active = smoke >= 3 if metric == "Smoke" else taint > 0
        require(obj["Automator"]["State"] == on(active), f"Bad output at {x}")
        return key, (smoke, taint)

    smoke_id, smoke = meter(22, "Smoke", "GreaterOrEqual", 3)
    taint_id, taint = meter(23, "Contamination", "Greater", 0)
    depth_id, depth = instrument("DepthSensor", 25, 11, 5)
    relay_id, relay = instrument("Relay", 24)
    lamp_id, lamp = instrument("Indicator", 25)
    gate_id, gate = instrument("Floodgate", 24, 10)
    require(depth["DepthSensor"] == {"Mode": "Greater", "Threshold": 4 + SETTINGS[mode][0]},
            "Wrong depth comparison")
    require(relay["Relay"] == {"Mode": "And", "Inputs": [smoke_id, depth_id], "InputsCount": 2}
            and gate["Automatable"]["Input"] == relay_id and lamp["Automatable"]["Input"] == taint_id,
            "Unexpected wiring")
    permitted = depth["Automator"]["State"] == "On"
    require(relay["Automator"]["State"] == on(smoke[0] >= 3 and permitted), "Unexpected saved relay output")
    require(gate["Floodgate"]["AutomationHeight"] == SETTINGS[mode][1], "Gate travel changed")
    return (smoke_id, taint_id, depth_id, relay_id, lamp_id, gate_id), (smoke, taint, permitted)


def check_air(folder, log, grove, queued, end):
    mode = (folder / "gate").read_text()
    profile = (folder / "polluted").read_text() if (folder / "polluted").exists() else ""
    polluted = bool(profile)
    ids, initial = verify_instruments(queued, mode)
    samples = TRACE.findall(log)
    water = re.findall(r"^BURN gate=(\d+) height=1 pond=(\S+) outlet=\S+ tree=(\S+) wet=(\w+)$", log, re.M)
    for track in (samples, water):
        require([int(row[0]) for row in track] == list(range(121)), "Incomplete circuit or manual gate override")
    require(initial == ((0, 0), (0, 0), mode != "air-high"), "Unexpected paused readings")
    openings, alerts, readings = [], [], []
    for step, row in enumerate(samples):
        _, s, t, nearby, taint, depth, threshold, available, relay, received, lamp = row
        enough = float(depth) > float(threshold)
        active = int(s) >= 3 and enough
        require(abs(float(threshold) - SETTINGS[mode][0]) < 1e-6 and available == on(enough),
                f"Depth condition failed at {step}")
        require(relay == on(active) and received == str(active), f"Wrong gate input at {step}")
        require(lamp == str(int(taint) > 0), f"Unexpected indicator at {step}")
        require(polluted or t == taint == "0", "Clean smoke tripped contamination")
        if active:
            openings.append(step)
        if lamp == "True":
            alerts.append(step)
        readings.append(((int(s), int(t)), (int(nearby), int(taint)), enough))
    require(readings[2][0] == (5, 7 if polluted else 0) and bool(alerts) == polluted, "Bad first plume")
    require(openings == ({"air-high": [], "air-notch": [2, 3]}.get(mode, [2])), "Unexpected pulse duration")
    if mode == "air-high":
        # A plume can thin without clearing its contamination. The two adjacent
        # instruments need not see the same peak at the edge of the cloud.
        require(readings[53][1] == (7, 7 if profile == "whole" else 0) and
                readings[58][1] == (2, 7 if profile == "whole" else 0), "Late plume signal changed")
    for step in (1, 4, 7, 10, 15, 25, 45, 58, 80, 120):
        name = {1: "first", 120: "after"}.get(step, f"gate-{step}" if step < 25 else f"step-{step}")
        state = Snapshot(folder / (name + ".timber"))
        steady_clock(queued, state)
        require(state.gate[0] == queued.gate[0] and state.tick == queued.tick + step, "Unexpected gate or clock")
        require(verify_instruments(state, mode) == (ids, readings[step]), f"Reading mismatch at {step}")
    lost = queued.wood(grove) - end.wood(grove)
    require(not end.burning and all(end.trees[i] == queued.trees[i] for i in grove), "Unexpected pine replacement")
    deaths = {i for i in end.dead if i not in queued.dead or end.trees[i] != queued.trees[i]}
    if mode == "air-high":
        require(not openings and not any(float(r[2]) for r in water) and end.gate[1] > .8 and
                deaths == grove and lost == queued.wood(grove), "Expected a blocked release")
    else:
        arrival = next((int(i) for i, _, _, wet in water if wet == "True"), None)
        require(arrival == (4 if SETTINGS[mode][1] == .85 else 3)
                and not deaths and not lost,
                "Expected water at the trunk and no losses")
    print(mode, "opening steps", openings, "indicator steps", len(alerts), "pond", end.gate[1],
          "fuel lost", lost, "deaths", len(deaths))


def resume_air(folder, control, log):
    source = control / "gate-4.timber"
    require((folder / "continue").read_text() == "gate-4" and "BURN review" not in log and
            source.read_bytes() == (folder / "copy" / (folder.name + ".timber")).read_bytes(),
            "Expected saved air circuit")
    a, b = Snapshot(source), Snapshot(folder / "queued.timber")
    require(a.cells == b.cells and a.transport == b.transport and a.gate == b.gate and
            verify_instruments(a, "air-high") == verify_instruments(b, "air-high"),
            "Paused air circuit changed on load")
    observations = TRACE.findall(log)
    reference = TRACE.findall((control / "game.log").read_text())[4:81]
    require([int(r[0]) for r in observations] == list(range(81)) and len(reference) == 77
            and "BURN finished step=80" in log, "Incomplete air replay")
    for step, (left, right) in enumerate(zip(reference, observations), 4):
        # Reload can sample water one native tick later than the observer.
        require(left[1:5] == right[1:5] and left[6:] == right[6:] and
                abs(float(left[5]) - float(right[5])) < .001, f"Signal diverged at {step}")
    for step in (7, 10, 15, 25, 45, 58, 80):
        a = Snapshot(control / (f"gate-{step}.timber" if step < 25 else f"step-{step}.timber"))
        b = Snapshot(folder / f"continued-{step-4}.timber")
        require(a.tick == b.tick and a.phase == b.phase and a.native_tick == b.native_tick and
                a.transport == b.transport and verify_instruments(a, "air-high") == verify_instruments(b, "air-high") and
                all(not ((x ^ y) & 0xe0f0) for x, y in zip(a.cells, b.cells)) and
                all(a.fuel(i) == b.fuel(i) for i in (ROOT, ROOT-1, ROOT+99, ROOT+100, OUTLET)),
                f"Circuit or fire divergence at {step}")
    print("Restored both readings, alert and depth interlock through step 80")
