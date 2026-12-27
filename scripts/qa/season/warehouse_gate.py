"""Check the native heat circuit independently of the fire outcome."""
import re

from check import Reading, require
from cooling import projection
from factory import read_world
from warehouse_bell import building_damage

MANUAL = {f"paper-open-{step}": step for step in (9, 12, 15)}
GATE_MODES = ("paper-closed", "paper-gate", "paper-sill", "paper-flow", "paper-trickle", "paper-unit", "paper-double", *MANUAL)

# A replay without the warehouse spark still deposits one clean unit on
# the bakery roof. Its chimney is on the opposite side of this settlement.
BAKERY_ROOF = 51 + 128 * (46 + 128 * 8)
CLEAN_ASH = 1 << 9
ASH_SOURCE = 1 << 15


def check_recovery(fields, opening_cells, final):
    require(not building_damage(final), "Connected warehouse district still damaged at dawn")
    last = fields[max(fields)]
    if not last:
        return

    roof = opening_cells[BAKERY_ROOF]
    require(last == {BAKERY_ROOF: (roof, CLEAN_ASH)}, "Unexpected heat, smoke, fire or ash at dawn")
    worked = any(e["Template"] == "Bakery.Folktails"
                 and e["Components"]["BlockObject"]["Coordinates"] == dict(X=50, Y=44, Z=5)
                 and e["Components"].get("Wildfire.WorkshopExhaust", {}).get("Work", 0) > 0
                 for e in final["Entities"])
    deposits = [row[BAKERY_ROOF] for row in fields.values() if BAKERY_ROOF in row]
    falling = (roof, ASH_SOURCE | CLEAN_ASH)
    settled = (roof, CLEAN_ASH)
    require(worked and not roof & 0xe0f0 and deposits[0] == falling
            and all(row in (falling, settled) for row in deposits), "Unexplained bakery roof ash")


def layout(entities):
    return {e["Id"]: (e["Template"], e["Components"].get("BlockObject")) for e in entities}


def sensor_settings(cells, box, exposed, flame_enabled):
    # Heat includes buried cells only in the all-ground cache. Flame samples
    # the entire box but requires remaining fuel in the burning cell.
    packed = [cells.get(i, (0,))[0] for i in box]
    settings = dict(Threshold=6, Mode="GreaterOrEqual", Scope="Exposed",
                    Reading=max(c >> 4 & 15 for c in packed),
                    Exposed=max(cells.get(i, (0,))[0] >> 4 & 15 for i in exposed))
    if flame_enabled:
        settings.update(OtherThreshold=1, Flame=max((c >> 13 for c in packed if c & 15), default=0))
    return settings


def check_setup(opening, setup, mode, flame_enabled):
    before, after = layout(opening["Entities"]), layout(setup["Entities"])
    require(before.items() <= after.items(), "Existing path or building moved")
    require(any(t == "Path" and b["Coordinates"] == dict(X=92, Y=74, Z=5) for t, b in before.values()),
            "Missing road between gate and warehouse")
    extra = [e for e in setup["Entities"] if e["Id"] not in before]
    sites = {}
    for entity in extra:
        pos = entity["Components"]["BlockObject"]["Coordinates"]
        sites[pos["X"], pos["Y"], pos["Z"]] = entity
    require(len(extra) == 5 and {pos: e["Template"] for pos, e in sites.items()} == {
        (91, 76, 5): "Levee.Folktails", (93, 76, 5): "Levee.Folktails", (92, 77, 5): "Levee.Folktails",
        (92, 75, 5): "Floodgate.Folktails", (90, 75, 5): "Wildfire.HeatSensor.Folktails"
    }, "Wrong reservoir or sensor position")
    sensor = sites[90, 75, 5]
    config = sensor["Components"]
    gate = sites[92, 75, 5]["Components"]
    source = None if mode == "paper-closed" or mode in MANUAL else sensor["Id"]
    require(gate.get("Automatable", {}).get("Input") == source and gate["Floodgate"]["Height"] == 1
            and gate["Floodgate"]["AutomationHeight"] == (.85 if mode == "paper-sill" else 0),
            "Incorrect wiring or gate height")
    require(opening["Singletons"]["TerrainMap"] == setup["Singletons"]["TerrainMap"], "Terrain changed")
    terrain = setup["Singletons"]["TerrainMap"]["Voxels"]["Array"].split()
    box = [x + 128*(y + 128*z) for z in range(3, 8) for y in range(73, 78) for x in range(88, 93)]
    exposed = [i for i in box if terrain[i] == "0"]
    require(config["Wildfire.HeatSensor"] == sensor_settings({}, box, exposed, flame_enabled)
            and config["Automator"]["State"] == "Off", "Unexpected initial heat sensor")
    return box, exposed


def check_command(log, mode):
    events = re.findall(r"^WAREHOUSE_OPEN (.*)$", log, re.M)
    if mode not in MANUAL:
        require(not events, "Unexpected manual gate command")
        return
    require(len(events) == 1, "Expected one manual gate command")
    match = re.fullmatch(r"after=(\d+) seconds=([0-9.]+)", events[0])
    require(match and int(match[1]) == MANUAL[mode] and float(match[2]) > 0, "Mistimed gate command")
    print("Manual gate opened after step", match[1], "elapsed seconds from ignition", match[2])


def check_flow(rows, mode, peaks):
    opened = MANUAL.get(mode)
    connected = mode != "paper-closed" and opened is None
    require([int(r["step"]) for r in rows] == list(range(len(peaks))), "Incomplete circuit observations")
    fill = {"paper-trickle": .05, "paper-unit": .2, "paper-double": .4}.get(mode, .9)
    first_signal = None
    arrivals = {}
    for step, row in enumerate(rows):
        # Native automation can sample just before or just after a fire commit.
        heat = int(row["heat"])
        require(heat in peaks[max(0, step-1):step+1] and int(row["threshold"]) == 6,
                f"Sensor disagrees with exposed field at {step}")
        signal = heat >= 6
        expected_height = 0 if opened is not None and step > opened else 1
        require(row["signal"] == ("On" if signal else "Off") and row["wired"] == str(connected)
                and row["input"] == str(connected and signal) and float(row["height"]) == expected_height,
                f"Gate input disagrees with sensor at {step}")
        if signal and first_signal is None:
            first_signal = step
        depth = {key: float(row[key]) for key in ("pond", "outlet", "road", "paper")}
        require(all(0 <= d <= fill + 1e-7 for d in depth.values()), "Unexpected water depth")
        require(row["wet"] == str(depth["paper"] > 0), "Warehouse water contact mismatch")
        for key in ("outlet", "road", "paper"):
            if depth[key] > 0:
                arrivals.setdefault(key, step)
    require(first_signal and fill - .005 < float(rows[1]["pond"]) <= fill + 1e-7, "Missing alarm or reservoir charge")
    if mode == "paper-trickle":
        require(not arrivals and float(rows[-1]["pond"]) == 0, "Expected the shallow charge to disappear in place")
    elif connected or opened is not None:
        earliest = opened + 1 if opened is not None else first_signal
        require("outlet" in arrivals and earliest <= arrivals["outlet"], "No release at the expected time")
        require("road" in arrivals and arrivals["outlet"] <= arrivals["road"], "Water bypassed the road")
        if mode == "paper-unit":
            require("paper" not in arrivals, "Expected the single unit to stop at the road")
        else:
            require("paper" in arrivals and arrivals["road"] <= arrivals["paper"], "Release missed warehouse")
    else:
        require(not arrivals, "Unwired gate leaked")
    return first_signal, arrivals


def samples(log):
    return [dict(re.findall(r"(\w+)=(\S+)", line)) for line in log.splitlines() if line.startswith("WAREHOUSE_GATE ")]


def audit_gate(folder, log, mode, start, opening, fields, final):
    setup = Reading(folder / "equipped.timber", 128)
    require((setup.time, setup.tick, setup.phase, setup.seed) == (start.time, start.tick, start.phase, start.seed)
            and not projection(setup), "Reservoir setup advanced time or started a fire")
    # Use the pinned package, not the save under test, to distinguish old
    # heat-only replays from a new sensor losing its flame settings.
    locale = (folder / "probe/Localizations/enUS.csv").read_text()
    flame_enabled = any(line.startswith("Wildfire.HeatSensor.Flame,") for line in locale.splitlines())
    box, exposed = check_setup(opening, read_world(setup.path), mode, flame_enabled)
    peaks = [0] + [max(cells.get(i, (0,))[0] >> 4 & 15 for i in exposed) for cells in fields.values()]
    rows = samples(log)
    check_command(log, mode)
    alarm, arrival = check_flow(rows, mode, peaks)
    print("First alarm", alarm, "first water", arrival, "peak warehouse depth", max(float(r["paper"]) for r in rows))
    print("Warehouse wet observations", sum(r["wet"] == "True" for r in rows),
          "reservoir after first pulse", next((r["pond"] for r in rows[alarm:] if r["signal"] == "Off"), None))
    print("Damaged structures and stockpiles at dawn", len(building_damage(final)))
    if mode not in MANUAL and mode not in ("paper-closed", "paper-trickle", "paper-unit"):
        check_recovery(fields, start.cells, final)
    if mode == "paper-flow":
        flowing = Reading(folder / "flowing.timber", 128)
        require(arrival["outlet"] <= flowing.tick < arrival["paper"] and projection(flowing) == fields[flowing.tick],
                "Expected a checkpoint between the release and the first wet fire step")
        sensor, = [e["Components"]["Wildfire.HeatSensor"] for e in read_world(flowing.path)["Entities"]
                   if e["Template"] == "Wildfire.HeatSensor.Folktails"]
        # Automation may still show the previous commit. All three readings
        # must come from the same field, even when only heat drives the gate.
        require(any(sensor == sensor_settings(fields[t], box, exposed, flame_enabled)
                    for t in (flowing.tick - 1, flowing.tick)),
                "Saved heat sensor disagrees with the field during release")
