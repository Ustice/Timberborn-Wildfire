"""Compare one stocked station with the same station paused, on the spreading Iron Teeth start."""
import csv
import json
import re
import zipfile

from check import Reading, burning_fuel, digest, read_wind, require
from player_receipt import check_build


TILES = 128 * 128
POST = "Wildfire.WardenStation.IronTeeth"
PATH = {(x, 69, 5) for x in range(71, 74)} | {(71, y, 5) for y in range(70, 78)} | {(69, 77, 5), (70, 77, 5)}


def preparation(scenario):
    mode, _, layout = scenario.partition("-")
    require(mode in ("active", "paused") and scenario in (mode, mode+"-gap", mode+"-ring", mode+"-watch"),
            "Unknown Waterfalls preparation")
    removed = set()
    if layout in ("gap", "ring"):
        removed.update([(71, 79, 5), (71, 81, 5)])
    if layout == "ring":
        removed.update([(69, 80, 5), (70, 81, 5)])
    return mode, removed


def entities(path):
    with zipfile.ZipFile(path) as archive:
        rows = json.loads(archive.read("world.json"))["Entities"]
    result = {e["Id"]: e for e in rows}
    require(len(rows) == len(result), "Repeated native identity")
    return result


def coords(entity):
    position = entity["Components"]["BlockObject"]["Coordinates"]
    return tuple(position[k] for k in "XYZ")


def supply(entity):
    components = entity["Components"]
    total = 0
    for inventory in ("Inventory:Wildfire.WardenEquipment", "Inventory:Wildfire.WardenStation"):
        for good in components.get(inventory, {}).get("Storage", {}).get("Goods", []):
            require(good["Good"] == "Water" and good["Amount"] > 0, "Unexpected firefighting supply")
            total += good["Amount"]
    return total


def receipts(log, steps):
    observed = []
    shots = {}
    pending = None
    for line in log.splitlines():
        hit = re.fullmatch(r'wildfire_warden beaver=([\da-f-]+) phase=Returning cell=(\d+) status="Water applied"', line)
        if hit:
            require(pending is None, "Two sprays in one dispatch")
            pending = (hit[1], int(hit[2]))
        settled = re.fullmatch(r"WATERFALLS settled=(\d+)", line)
        if settled:
            tick = int(settled[1])
            observed.append(tick)
            if pending:
                shots[tick] = pending
                pending = None
    require(pending is None and observed == list(steps), "Missing or reordered post observations")
    return shots


def first_new_tile(opening, steps, observed):
    initial = {i % TILES for i, cell in enumerate(opening) if burning_fuel(cell)}
    for update, tick in observed:
        if any(burning_fuel(cell) and i % TILES not in initial for i, (cell, _) in steps[tick].items()):
            return update
    return None


def spray_aftermath(steps, tick, target):
    # A higher or lower layer can keep burning after the target goes out.
    other_layer = any(i != target and i % TILES == target % TILES and burning_fuel(cell)
                      for i, (cell, _) in steps[tick].items())
    relit = next((t - tick for t, rows in steps.items()
                  if t > tick and target in rows and burning_fuel(rows[target][0])), None)
    return other_layer, relit


def burning_tiles(cells):
    # World coordinates at the station door are (69.5, 5, 77.5).
    return len({i % TILES for i, cell in cells
                if burning_fuel(cell) and
                (i % 128 - 69)**2 + (i // 128 % 128 - 77)**2 + (i // TILES - 5)**2 <= 20**2})


def panel_readings(folder, log, opened, steps):
    with (folder/"probe/Localizations/enUS.csv").open() as file:
        loc = {r[0]: r[1] for r in csv.reader(file) if len(r) >= 2}
    if "Wildfire.ShowFire.One" not in loc:
        return
    visits = re.findall(r"^WATERFALLS panel=(\d+) entrance=\(([^)]+)\) label=(.+)$", log, re.M)
    require(visits and int(visits[0][0]) == opened.tick and visits[-1][2] == "-", "Missing panel transition")
    peak = 0
    previous = -1
    for tick, entrance, label in visits:
        tick = int(tick)
        require(previous < tick and tuple(map(float, entrance.split(","))) == (69.5, 5, 77.5),
                "Unexpected panel clock or entrance")
        previous = tick
        cells = (enumerate(opened.cells) if tick == opened.tick
                 else ((i, cell) for i, (cell, _) in steps[tick].items()))
        count = burning_tiles(cells)
        expected = "-" if not count else (loc["Wildfire.ShowFire.One"] if count == 1
                                          else loc["Wildfire.ShowFire.Many"].format(count))
        require(label == expected, f"Wrong tile count at {tick}: {label} instead of {expected}")
        peak = max(peak, count)
    print("Panel changes", len(visits), "largest displayed tile count", peak)


def check_watch(state, post_id, mode, shots):
    post = state[post_id]
    require(supply(post) == 20 and sum(map(supply, state.values())) == 20,
            "Expected a full station and empty packs before the alarm")
    workers = [e for e in state.values() if e["Components"].get("Worker", {}).get("Workplace") == post_id]
    if mode == "paused":
        require(not workers and not shots, "Paused control had a Warden")
        return
    require(len(workers) == 1, "Expected one Warden on duty")
    worker = workers[0]
    duty = worker["Components"]["BehaviorManager"]
    require(duty["RunningBehavior"] == post_id + ":WaitInsideIdlyWorkplaceBehavior" and
            duty["RunningExecutorId"] == "WaitExecutor", "Warden was not waiting inside")
    require(shots and shots[min(shots)][0] == worker["Id"], "First spray did not come from the waiting Warden")


def check_alarm(opened, alarm, steps, shots):
    root = 70 + 128 * 80 + TILES * 5
    require((alarm.tick, alarm.time, alarm.phase, alarm.seed) ==
            (40, opened.time + 50, opened.phase, opened.seed), "Wrong watch clock or seed")
    require(all(not any(cell >> 13 for cell, _ in steps[t].values()) for t in range(opened.tick + 1, 41))
            and not any(cell & 0xe0f0 or air & 0x38 for cell, air in steps[40].values()),
            "Fire or smoke carried over into the watch")
    require([i for i, (cell, _) in steps[41].items() if burning_fuel(cell)] == [root],
            "Expected a single new ignition on the original pine")
    require(not shots or min(shots) > 41, "Water applied before the watch fire")


def audit_post(folder, log, opened, end, steps, observed, alarm):
    scenario = (folder/"waterfalls-post").read_text()
    mode, expected = preparation(scenario)
    require((folder/"cooling").read_text() == "it-spread", "Wrong station trial")
    equipped = Reading(folder/"equipped.timber", 128)
    require((equipped.tick, equipped.phase, equipped.time, equipped.seed, equipped.cells, equipped.air) ==
            (opened.tick, opened.phase, opened.time, opened.seed, opened.cells, opened.air), "Setup changed the fire")
    original, built, final = map(entities, [opened.path, equipped.path, end.path])
    added = [e for key, e in built.items() if key not in original]
    removed = [original[key] for key in original.keys()-built.keys()]
    require(len(removed) == len(expected) and
            {coords(e) for e in removed if e["Template"] == "Pine" and
             e["Components"].get("LivingNaturalResource", {}).get("IsDead")} == expected, "Unexpected thinning")
    require(len(added) == len(PATH)+1 and
            {coords(e) for e in added if e["Template"] == "Path"} == PATH, "Expected only the road and post")
    post, = [e for e in added if e["Template"] == POST]
    require(coords(post) == (68, 74, 5) and post["Id"] in final and supply(post) == 20 and
            post["Components"]["WorkplacePriority"]["Priority"] == "VeryHigh" and
            post["Components"]["Workplace"]["DesiredWorkers"] == 1, "Unexpected post")
    for e in (post, final[post["Id"]]):
        require(e["Components"].get("PausableBuilding", {}).get("Paused", False) == (mode == "paused"),
                "Workplace pause changed")
    # Quit can advance another tick after the dawn save and observer flush.
    before, end_marker, after = log.partition("SEASON finished day=2")
    require(end_marker and "Water applied" not in after, "Missing dawn or unaccounted spray during shutdown")
    shots = receipts(before, steps)
    watch = scenario.endswith("-watch")
    require(watch == (alarm is not None) == ("SEASON before-alarm " in before), "Missing or unexpected watch alarm")
    if watch:
        check_alarm(opened, alarm, steps, shots)
        check_watch(entities(alarm.path), post["Id"], mode, shots)
    panel_readings(folder, before, opened, steps)
    remaining = sum(map(supply, final.values()))
    require(remaining + len(shots) == 20, "Station and pack water do not reconcile with sprays")
    if mode == "paused":
        require(not shots and "wildfire_warden " not in log, "Paused station dispatched")
    else:
        require(shots and all(worker in original and original[worker]["Template"] == "BeaverAdult"
                              for worker, _ in shots.values()), "No delivery by an original worker")
    for tick, (_, cell) in shots.items():
        before = steps[tick-1].get(cell, (0, 0))[0] if tick-1 in steps else opened.cells[cell]
        after = steps[tick].get(cell, (0, 0))[0]
        require(burning_fuel(before) and not after >> 13, "Spray did not extinguish burning fuel")
        other_layer, relit = spray_aftermath(steps, tick, cell)
        print("Water", tick, cell, "flame", before >> 13, "to", after >> 13,
              "another layer burning", other_layer, "fire steps until target relights", relit)
    times = {tick: update for update, tick in observed}
    spread = first_new_tile(opened.cells, steps, observed)
    print("First fire on a new tile at game update", spread)
    if watch:
        print("Game updates since new ignition, spread", spread - times[41] if spread is not None else None,
              "first water", times[min(shots)] - times[41] if shots else None)
    print(scenario, "sprays", len(shots), "remaining", remaining, "first water at game update",
          times[min(shots)] if shots else None)
    return shots


def lost_pines(folder):
    initial = entities(folder/"opening.timber")
    final = entities(folder/"end.timber")
    # Some living trees also die of thirst. Count a removed log yield only
    # where the game showed the burned remnant on that same original pine.
    records = re.findall(r"^wildfire_timberborn_tree_burned_leftover_applied "
                         r"stable_id=tree_cuttable:entity:([a-f0-9-]+) target=Pine\(Clone\) .*leftover_model_active=true$",
                         (folder/"game.log").read_text(), re.M)
    empty = {"Good": "Log", "Amount": 0}
    lost = {i for i, e in final.items() if i in initial and e["Template"] == initial[i]["Template"] == "Pine"
            and e["Components"].get("Yielder:Cuttable", {}).get("Yield") == empty and
            initial[i]["Components"].get("Yielder:Cuttable", {}).get("Yield") != empty}
    require(lost == set(records), "Burned pine IDs disagree with the saved log yields")
    return lost


def match_watch(paused, active, baseline, steps):
    # New trees can appear elsewhere during the lead-in. Compare every layer
    # of the affected columns and their immediate neighbours in both runs.
    a, b = [Reading(p/"before-alarm.timber", 128) for p in (paused, active)]
    affected = {i % TILES for trace in (baseline, steps) for rows in trace.values() for i in rows}
    differences = {i % TILES for i, (x, y) in enumerate(zip(a.cells, b.cells)) if x != y}
    for tile in differences:
        x, y = tile % 128, tile // 128
        nearby = {i + 128*j for i in range(max(x-1, 0), min(x+2, 128))
                  for j in range(max(y-1, 0), min(y+2, 128))}
        require(affected.isdisjoint(nearby), "Different materials near the fire before the alarm")
    require(a.air == b.air, "Different air before the alarm")
    print("Watch fields matched near fire, differing columns elsewhere", len(differences))


def match_wind(paused, active, baseline, steps):
    traces = [p/"wind.tsv" for p in (paused, active)]
    # The first station trials predate wind recording. Every watch and
    # every trial saving the first imported station field recorded wind.
    markers = ("wind.tsv", "post-field.timber", "before-alarm.timber")
    if not any((folder/name).exists() for folder in (paused, active) for name in markers):
        print("Historical station pair without wind observations")
        return
    require(all(path.is_file() for path in traces), "Missing station wind observations")
    left, right = (read_wind(path.read_text(), steps, held=False) for path in traces)
    # A successful spray can clear the active run long before the control.
    # Later weather over cold ash has no bearing on the fire comparison.
    last = max(t for trace in (baseline, steps) for t, rows in trace.items()
               if any(c & 0xe0f0 or air & 0x38 for c, air in rows.values()))
    require(all(left[t] == right[t] for t in steps if t <= last), "Wind differed during the fire")
    print("Station wind matched through", last)


def compare_posts(paused, active, control, treated):
    left, right = [(p/"waterfalls-post").read_text() for p in (paused, active)]
    require(preparation(left)[0] == "paused" and right == left.replace("paused", "active"),
            "Compare paused first and active second with matching trees and alarm")
    require(digest(paused/"player-package.json") == digest(active/"player-package.json"), "Different player files")
    builds = [check_build(p, (p/"game.log").read_text()) for p in (paused, active)]
    require(builds[0] == builds[1], "Different Steam builds or active mods")
    shots, steps = treated
    paused_shots, baseline = control
    require(not paused_shots and shots and list(baseline) == list(steps), "Incompatible observation windows")
    if left.endswith("-watch"):
        match_watch(paused, active, baseline, steps)
    match_wind(paused, active, baseline, steps)
    first = min(shots)
    target = shots[first][1]
    changed = next((t for t, rows in steps.items() if rows != baseline[t]), None)
    require(changed == first and baseline[first].get(target) != steps[first].get(target),
            "First field difference must include the first spray target at the instant of delivery")
    original, response = map(lost_pines, (paused, active))
    print("First field change at spray", first, "original pines with spent log yield", len(original), len(response),
          "only paused", len(original-response), "only active", len(response-original))
