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
    if mode == "pond":
        intake, = sources
        require(intake["BlockObject"]["Coordinates"] == {"X": 25, "Y": 14, "Z": 3} and
                intake["WaterInput"]["ContaminatedWaterAmount"] == 0, "Unexpected water source")
        credit = intake["WaterInput"]["CleanWaterAmount"]
        require(.89 < start <= .9 and 0 < depth < start and 0 <= credit < .2 and
                len(deliveries) == 1 and not returns and not end.dead - queued.dead,
                "Expected one delivery from the fire pond")
        print("Pond", start, "to", depth, "buffer", credit)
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
            task["Phase"] in (6, 7) and task["Donor"] == c["Worker"]["Workplace"] and
            entities[task["Bell"]]["Template"] == "Wildfire.FireBell.Folktails" and task["FireCell"] == 21023 and
            assignment["Assigned"] and c["Inventory:Wildfire.WardenEquipment"]["Storage"]["Goods"] ==
            [{"Good": "Water", "Amount": 1}], "Expected one authorized bucket")
    return actor["Id"], task, assignment


def resume_crew(folder, control, log):
    elapsed = int((folder / "crew-step").read_text())
    source = control / f"crew-{elapsed}.timber"
    paused = folder / "queued.timber"
    require(elapsed in (9, 10) and source.read_bytes() == (folder / "copy" / (folder.name + ".timber")).read_bytes()
            and "BURN review" not in log and f"BURN finished step={120-elapsed}" in log, "Wrong delivery checkpoint")
    require(delivery(source) == delivery(paused), "Loaded trip changed during paused save")
    a, b = Snapshot(source), Snapshot(paused)
    # DayNightCycle.Load can truncate its own fractional save by one native tick.
    clock_offset = b.native_tick - a.native_tick
    require(a.tick == b.tick and b.native_tick in (a.native_tick, a.truncated_tick) and a.phase == b.phase and
            a.cells == b.cells and a.transport == b.transport, "Paused field changed")
    events = TRACE.findall(log)
    hits = [int(row[0]) + elapsed for row in events if row[4]]
    recall = (folder / "recall").exists()
    require(len(events) == log.count("BURN crew=") and events and events[0][2] == "True"
            and events[-1][1:3] == ("Idle", "False") and
            not any(row[1] in ("FetchingWater", "AwaitingCredit") for row in events) and hits == ([] if recall else [11]),
            f"Unexpected pickup or delivery after reload, applications at {hits}")
    before, pond, _, intake = settlement(control / "after.timber")
    after, water, _, restored = settlement(folder / "after.timber", not recall)
    require(before == after and intake == restored and abs(pond - water) < .000001,
            "Worker, pond or intake changed on reload")
    if recall:
        tank = delivery(source)[2]["Destination"].split(":")[0]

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
    require(a.tick == b.tick and a.native_tick + clock_offset == b.native_tick and a.phase == b.phase and
            a.cells == b.cells and a.transport == b.transport and not b.burning and a.dead == b.dead,
            "Changed final fire, clock or grove")
    print("Resumed loaded bucket from", elapsed, "applied once at", hits, "pond", water, "native clock offset", clock_offset)
