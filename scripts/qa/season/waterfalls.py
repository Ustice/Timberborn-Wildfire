"""Compare one stocked station with the same station paused, on the spreading Iron Teeth start."""
import csv
import json
import re
import zipfile

from check import Reading, digest, require


TILES = 128 * 128
POST = "Wildfire.WardenStation.IronTeeth"
PATH = {(x, 69, 5) for x in range(71, 74)} | {(71, y, 5) for y in range(70, 78)} | {(69, 77, 5), (70, 77, 5)}


def preparation(scenario):
    mode, _, layout = scenario.partition("-")
    require(mode in ("active", "paused") and scenario in (mode, mode+"-gap", mode+"-ring"),
            "Unknown Waterfalls preparation")
    removed = set()
    if layout:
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


def burning(cell):
    return bool(cell >> 13 and cell & 15)


def first_new_tile(opening, steps, observed):
    initial = {i % TILES for i, cell in enumerate(opening) if burning(cell)}
    for update, tick in observed:
        if any(burning(cell) and i % TILES not in initial for i, (cell, _) in steps[tick].items()):
            return update
    return None


def spray_aftermath(steps, tick, target):
    # A higher or lower layer can keep burning after the target goes out.
    other_layer = any(i != target and i % TILES == target % TILES and burning(cell)
                      for i, (cell, _) in steps[tick].items())
    relit = next((t - tick for t, rows in steps.items()
                  if t > tick and target in rows and burning(rows[target][0])), None)
    return other_layer, relit


def burning_tiles(cells):
    # World coordinates at the station door are (69.5, 5, 77.5).
    return len({i % TILES for i, cell in cells
                if burning(cell) and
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


def audit_post(folder, log, opened, end, steps, observed):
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
        require(burning(before) and not after >> 13, "Spray did not extinguish burning fuel")
        other_layer, relit = spray_aftermath(steps, tick, cell)
        print("Water", tick, cell, "flame", before >> 13, "to", after >> 13,
              "another layer burning", other_layer, "fire steps until target relights", relit)
    times = {tick: update for update, tick in observed}
    print("First fire on a new tile at game update", first_new_tile(opened.cells, steps, observed))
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


def compare_posts(paused, active, control, treated):
    (first_mode, trees), (second_mode, other) = (preparation((p/"waterfalls-post").read_text())
                                                 for p in (paused, active))
    require((first_mode, second_mode) == ("paused", "active") and trees == other,
            "Compare paused first and active second with matching trees")
    require(digest(paused/"player-package.json") == digest(active/"player-package.json"), "Different player files")
    shots, steps = treated
    paused_shots, baseline = control
    require(not paused_shots and shots and list(baseline) == list(steps), "Incompatible observation windows")
    first = min(shots)
    target = shots[first][1]
    changed = next((t for t, rows in steps.items() if rows != baseline[t]), None)
    require(changed == first and baseline[first].get(target) != steps[first].get(target),
            "First field difference must include the first spray target at the instant of delivery")
    original, response = map(lost_pines, (paused, active))
    print("First field change at spray", first, "original pines with spent log yield", len(original), len(response),
          "only paused", len(original-response), "only active", len(response-original))
