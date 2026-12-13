"""Follow a staffed Fire Bell without assigning a beaver or ordering a trip."""
import json
import re
from zipfile import ZipFile

from snapshot import Snapshot, require, steady_clock

TRACE = re.compile(r"^BURN crew=(\d+) phase=(\w+) loaded=(True|False) assigned=True abort=(\w*) "
                   r"hit=(.*?) fire=(\d*) approach=(.*?) shore=(.*?) at=", re.M)


def settlement(file, volunteers=True):
    with ZipFile(file) as archive:
        data = json.loads(archive.read("world.json"))
    entities = data["Entities"]
    flag, = [e for e in entities if e["Template"] == "LumberjackFlag.Folktails"]
    require(flag["Components"]["Wildfire.FireBrigadeWorkplace"]["Volunteers"] == volunteers, "Wrong volunteer setting")
    actor, = [e for e in entities if e["Components"].get("Worker", {}).get("Workplace") == flag["Id"]]
    c = actor["Components"]
    require(not c.get("Wildfire.BorrowedDutyExecutor", {}).get("Phase") and
            not c["Wildfire.BorrowedReturn"]["Assigned"] and
            not c.get("Inventory:Wildfire.WardenEquipment", {}).get("Storage", {}).get("Goods"),
            "Unfinished volunteer assignment")
    columns = data["Singletons"]["WaterMapNew"]["WaterColumns"]["Array"].split()
    pond = float(columns[1425].split(":")[0])
    terrain = int(data["Singletons"]["TerrainMap"]["Voxels"]["Array"].split()[15000 + 1425])
    sources = [e["Components"] for e in entities if e["Template"] == "Wildfire.NaturalWaterIntake"]
    return (actor["Id"], flag["Id"]), pond, terrain, sources


def check_crew(folder, log, grove, queued, end):
    mode = (folder / "staffed").read_text()
    before, start, terrain, existing = settlement(folder / "queued.timber")
    after, depth, final_terrain, sources = settlement(folder / "after.timber")
    require(before == after and not existing and terrain == final_terrain == int(mode == "river"),
            "Worker, workplace or terrain changed")
    require(not end.burning and all(queued.trees[i] == end.trees[i] for i in grove), "Changed grove")
    require(not (end.dead - queued.dead - grove), "Unexpected losses outside grove")
    events = TRACE.findall(log)
    require(len(events) == log.count("BURN crew=") and events[0][1:3] == events[-1][1:3] == ("Idle", "False"),
            "Worker lost assignment or never returned")
    require(re.search(r"^BURN step=1 .*keeper=True ", log, re.M), "Keeper absent at ignition")
    deliveries, returns, changes = [], [], []
    loaded, target, approach = False, None, None
    for step, phase, full, abort, hit, fire, point, shore in events:
        if phase == "ApproachingFire":
            require(full == "True" and fire and point and shore, "Missing bucket or route")
            if loaded:
                require(target == fire and approach != point, "Changed target or repeated route")
                changes.append(int(step))
            loaded, target, approach = True, fire, point
        if hit:
            require(phase == "Returning" and full == "False" and not abort and loaded and target == fire,
                    "Unexpected water application")
            deliveries.append(int(step))
            loaded = False
        elif loaded and full == "False":
            returns.append(int(step))
            loaded = False
    require(not loaded, "Unresolved bucket")
    for step in (25, 45, 58, 80):
        state = Snapshot(folder / f"step-{step}.timber")
        steady_clock(queued, state)
        require(state.tick == queued.tick + step and not state.gate[2], "Unexpected timing or surface flood")
    if mode in ("pond", "last"):
        intake, = sources
        require(intake["BlockObject"]["Coordinates"] == {"X": 25, "Y": 14, "Z": 3} and
                intake["WaterInput"]["ContaminatedWaterAmount"] == 0, "Unexpected water source")
        credit = intake["WaterInput"]["CleanWaterAmount"]
        if mode == "last":
            enough = .209 < start <= .21 and depth == 0 and 0 <= credit < .000005
        elif (folder / "crew-5.timber").exists():
            enough = .89 < start <= .9 and .62 < depth < .63 and 0 <= credit < .000005
        else:
            # Older recordings predate the shorter draw and the walk-to-pond checkpoint.
            enough = .89 < start <= .9 and .42 < depth < .43 and .19 < credit < .2
        require(enough and
                len(deliveries) == 1 and not returns and not end.dead - queued.dead,
                "Expected one delivery from the fire pond")
        print("Pond", start, "to", depth, "buffer", credit)
    elif mode == "shallow":
        require(.099 < start <= .10 and 0 < depth < start and sources and
                all(s["BlockObject"]["Coordinates"] != {"X": 25, "Y": 14, "Z": 3} for s in sources),
                f"Expected river dispatch without drawing the shallow pond, depth {depth}")
        print("Shallow pond", start, "to", depth)
    else:
        require(start == depth == 0 and sources, "Unexpected local water or no intake")
    print("Applications", deliveries, "unused returns", returns, "changed approaches", changes,
          "new deaths", len(end.dead - queued.dead), "pine fuel", sum(sum(end.fuel(i)) for i in grove))


def delivery(file):
    with ZipFile(file) as archive:
        data = json.loads(archive.read("world.json"))
    entities = {e["Id"]: e for e in data["Entities"]}
    actor, = [e for e in entities.values() if "Wildfire.BorrowedDutyExecutor" in e["Components"]]
    c = actor["Components"]
    task = c["Wildfire.BorrowedDutyExecutor"]
    assignment = c["Wildfire.BorrowedReturn"]
    require(task["WaterSortie"] and not task["ReturnOnly"] and not task["Cancel"] and
            task["Phase"] in (3, 4, 5, 6, 7) and task["Donor"] == c["Worker"]["Workplace"],
            "Expected volunteer on water duty")
    goods = c.get("Inventory:Wildfire.WardenEquipment", {}).get("Storage", {}).get("Goods", [])
    full = task["Phase"] in (6, 7)
    require(goods == ([{"Good": "Water", "Amount": 1}] if full else []), "Wrong cargo")
    if task["Phase"] != 3:
        require(entities[task["Bell"]]["Template"] == "Wildfire.FireBell.Folktails" and
                task["FireCell"] == 21023 and assignment["Assigned"], "Wrong authorization")
    if task["Phase"] in (4, 5):
        require(entities[task["Intake"]]["Template"] == "Wildfire.NaturalWaterIntake" and
                task["Shore"] == task["Destination"], "Lost original shore")
    return actor["Id"], task, assignment


def intake_at(file):
    with ZipFile(file) as archive:
        entities = json.loads(archive.read("world.json"))["Entities"]
    source, = [e for e in entities if e["Template"] == "Wildfire.NaturalWaterIntake"]
    return source["Components"]


def compare_fire(start, a, b, clock_offset):
    require(a.tick == b.tick and a.native_tick + clock_offset == b.native_tick and a.phase == b.phase and
            a.transport == b.transport and not b.burning and a.dead == b.dead, "Changed transport, clock or deaths")
    # Only allow a new native tree far outside the grove. The other run must
    # have empty space at exactly those cells. Never mask water or combustion.
    changes = {i for i, (x, y) in enumerate(zip(a.cells, b.cells)) if x != y}
    allowed = set()
    for current, other in ((a, b), (b, a)):
        for i in current.plants.keys() - start.plants.keys() - other.plants.keys():
            height = {"Pine": 3, "Birch": 2}.get(current.plants[i], 0)
            if abs(i % 100 - 23) <= 16:
                continue
            for j in range(i, i + 5000 * height, 5000):
                cell = current.cells[j]
                if other.cells[j] == 0 and cell & 15 and not cell & 0xecf0:
                    allowed.add(j)
    require(changes <= allowed, f"Unexpected field differences {sorted(changes - allowed)[:8]}")
    if changes:
        print("Cold cells of remote native trees", len(changes), sorted(a.plants.items() ^ b.plants.items())[:8])


def resume_crew(folder, control, log):
    elapsed = int((folder / "crew-step").read_text())
    source = control / f"crew-{elapsed}.timber"
    paused = folder / "queued.timber"
    require(5 <= elapsed <= 10 and source.read_bytes() == (folder / "copy" / (folder.name + ".timber")).read_bytes()
            and "BURN review" not in log and f"BURN finished step={120-elapsed}" in log, "Wrong delivery checkpoint")
    trip = delivery(source)
    require(trip == delivery(paused), "Trip changed during paused save")
    phase = trip[1]["Phase"]
    if phase in (4, 5):
        saved = intake_at(source)
        posted = intake_at(paused)
        receipt = saved["Wildfire.NaturalWaterOwnership"].get("CleanReceipt", 0)
        expected = saved["WaterInput"]["CleanWaterAmount"] + receipt
        require("CleanReceipt" not in posted["Wildfire.NaturalWaterOwnership"] and
                abs(posted["WaterInput"]["CleanWaterAmount"] - expected) < .0000001 and
                posted["WaterInput"]["ContaminatedWaterAmount"] == 0, "Missing or repeated receipt")
        print("Restored settled withdrawal", receipt, "into native intake", expected)
    start, paused_field = Snapshot(source), Snapshot(paused)
    # DayNightCycle.Load can truncate its own fractional save by one native tick.
    clock_offset = paused_field.native_tick - start.native_tick
    require(start.tick == paused_field.tick and paused_field.native_tick in (start.native_tick, start.truncated_tick) and
            start.phase == paused_field.phase and start.cells == paused_field.cells and
            start.transport == paused_field.transport, "Paused field changed")
    events = TRACE.findall(log)
    hits = [int(row[0]) + elapsed for row in events if row[4]]
    recall = (folder / "recall").exists()
    control_hits = [int(row[0]) for row in TRACE.findall((control / "game.log").read_text()) if row[4]]
    require(len(control_hits) == 1 and len(events) == log.count("BURN crew=") and events and
            (events[0][2] == "True") == (phase in (6, 7)) and events[-1][1:3] == ("Idle", "False") and
            hits == ([] if recall or phase == 3 else control_hits), f"Unexpected applications at {hits}")
    if phase not in (4, 5):
        require(not any(row[1] in ("FetchingWater", "AwaitingCredit") for row in events), "Second pickup")
    before, pond, _, intake = settlement(control / "after.timber")
    after, water, _, restored = settlement(folder / "after.timber", not recall)
    require(before == after, "Volunteer or employer changed on reload")
    if recall and phase in (4, 5):
        require(all(row[2] == "False" for row in events) and restored == [posted],
                "Cancelled pickup moved water after load")
        print("Recalled before pickup, intake held", expected, "pond", water)
        return
    require(intake == restored and abs(pond - water) < .000001, "Pond or intake changed on reload")
    if recall:
        tank = trip[2]["Destination"].split(":")[0]

        def stored(path):
            with ZipFile(path) as archive:
                entities = json.loads(archive.read("world.json"))["Entities"]
            c, = [e["Components"] for e in entities if e["Id"] == tank]
            unit, = c["Inventory:Stockpile"]["Storage"]["Goods"]
            require(unit["Good"] == "Water", "Changed return tank")
            return unit["Amount"]

        require(any(row[1:3] == ("Returning", "True") for row in events) and
                stored(folder / "crew-7.timber") == stored(source) + 1, "Missing tank return")
        print("Recalled while paused, one loaded return, no second pickup or application")
        return
    a, b = Snapshot(control / "after.timber"), Snapshot(folder / "after.timber")
    compare_fire(start, a, b, clock_offset)
    print("Resumed phase", phase, "from", elapsed, "applied at", hits, "pond", water, "native clock offset", clock_offset)
