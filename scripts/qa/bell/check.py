"""Match actual worker transitions to native end-of-trial saves. Never export the saves."""
import base64
import json
import struct
import sys
import zipfile
from pathlib import Path

from delivery import check_alarm, check_growth

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "field"))
from player_receipt import check_archive, check_package


def require(ok, message):
    if not ok:
        raise ValueError(message)


def read_save(file):
    with zipfile.ZipFile(file) as archive:
        return json.loads(archive.read("world.json"))


def fields(data):
    header, line, *_ = data["Singletons"]["WildfireRuntime"]["Snapshot"].splitlines()
    parts = line.split("\t")
    if header == "WF\t1":
        require(parts[:4] == ["FIRE", "100", "50", "23"] and len(parts) == 7, "Unexpected legacy grid")
        cells, air = (base64.b64decode(encoded, validate=True) for encoded in parts[5:])
        require(len(cells) == 230000 and len(air) == 460000, "Incomplete legacy field")
        return int(parts[4]), cells, air
    require(header == "WF\t2" and len(parts) == 2 and parts[0] == "OWNED", "Expected owned material")
    raw = base64.b64decode(parts[1], validate=True)
    version, schema, w, h, depth, tick, seed = struct.unpack_from("<7I", raw)
    require((version, schema, w, h, depth, seed) == (4, 1, 100, 50, 33, 1397443006), "Unexpected new grid")
    n = w * h * depth
    require(all(struct.unpack_from("<I", raw, offset)[0] == n for offset in (100, 104 + n*2))
            and len(raw) >= 108 + n*6, "Incomplete owned field")
    return tick, raw[104:104+n*2], raw[108+n*2:108+n*6]


def world(file, fresh=False):
    data = read_save(file)
    entities = {e["Id"]: e for e in data["Entities"]}
    require(len(entities) == len(data["Entities"]), "Duplicate entity")
    if fresh:
        require("WildfireRuntime" not in data["Singletons"], "Unexpected saved fire")
        return entities, 0, None
    tick, cells, _ = fields(data)
    return entities, tick, [struct.unpack_from("<H", cells, 2*i)[0] for i in (21023, 26023, 31023)]


def tanks(entities):
    result = {}
    for key, e in entities.items():
        if e["Template"] not in ("SmallTank.Folktails", "MediumTank.Folktails"):
            continue
        goods = e["Components"]["Inventory:Stockpile"]["Storage"]["Goods"]
        (water,) = goods
        require(water["Good"] == "Water", "Unexpected tank contents")
        result[key] = water["Amount"]
    return result


def rack(entities):
    bell, = [e for e in entities.values() if e["Template"] == "Wildfire.FireBell.Folktails"]
    c = bell["Components"]
    require(not c.get("Wildfire.FireBell", {}).get("AllowTankWater"), "Unexpected backup permission")
    goods = c.get("Inventory:Wildfire.BucketReturns", {}).get("Storage", {}).get("Goods", [])
    require(goods in ([], [{"Good": "Water", "Amount": 1}]), "Unexpected bucket returns")
    return bell["Id"] + ":Wildfire.BucketReturns", len(goods)


def check_checkpoint(folder, original, flag, worker, destination, log, start):
    saved, tick, _ = world(folder / "return.timber")
    require(start < tick < start + 25 and log.splitlines().count(f"BELL saved return at {tick - start}") == 1, "Wrong return checkpoint")
    require(saved[flag]["Components"]["PausableBuilding"]["Paused"], "Flag resumed before save")
    c = saved[worker]["Components"]
    task = c["Wildfire.BorrowedDutyExecutor"]
    binding = c["Wildfire.BorrowedReturn"]
    require(task["ReturnOnly"] and not task["WaterSortie"] and task["Phase"] == 3, "Wrong return intent")
    require(binding["Assigned"] and binding["Destination"] == task["ReturnInventory"] == destination,
            "Lost return assignment")
    require(c["Inventory:Wildfire.WardenEquipment"]["Storage"]["Goods"] == [{"Good": "Water", "Amount": 1}]
            and tanks(saved) == tanks(original) and rack(saved) == rack(original), "Expected one bucket before deposit")


def loaded_volunteer(entities):
    holders = {key: e["Components"]["Inventory:Wildfire.WardenEquipment"]["Storage"]["Goods"]
               for key, e in entities.items()
               if e["Components"].get("Inventory:Wildfire.WardenEquipment", {}).get("Storage", {}).get("Goods")}
    require(len(holders) == 1 and next(iter(holders.values())) == [{"Good": "Water", "Amount": 1}],
            "Expected one full bucket on one volunteer")
    return next(iter(holders))


def check_receiving_bell(folder, worker, replacement=False):
    if not (folder / "incoming").exists():
        return
    lines = (folder / "game.log").read_text().splitlines()
    observed = [line for line in lines if line.startswith("BELL receiving ")]
    phases = [False] if replacement else [False, True]
    require(observed == [f"BELL receiving stored={stored} actor={worker}" for stored in phases],
            "Wrong receiving bell selection or deposit")
    for stored in phases:
        stage = "stored" if stored else "incoming"
        full = int(not stored)
        require((folder / f"bell-{stage}.png").is_file() and
                sum(line.startswith(f"BELL pin={stage} ") and line.endswith(f" full={full} empty=0 visible={full}")
                    for line in lines) == 1, "Wrong receiving bell pin")


def check_held(folder, control, remove):
    require(control and (control / "bell").read_text() == ("pause" if remove else "remove"), "Wrong source trial")
    source = control / ("return.timber" if remove else "after.timber")
    require(source.read_bytes() == (folder / "copy" / (folder.name + ".timber")).read_bytes(), "Wrong return copy")
    before, start, _ = world(source)
    after, end, _ = world(folder / ("after.timber" if remove else "held.timber"))
    worker = loaded_volunteer(before)
    if remove:
        require((control / "shore").exists() and rack(before)[1] == 0, "Expected an empty shore bell")
    require(loaded_volunteer(after) == worker and end >= start + 6, "Bucket changed hands or no time passed")
    require(not tanks(before) and not tanks(after) and
            not any(e["Template"] == "Wildfire.FireBell.Folktails" for e in after.values()), "Unexpected storage")
    c = after[worker]["Components"]
    require("Wildfire.BorrowedDutyExecutor" not in c and c["Wildfire.BorrowedReturn"] == {"Version": 1, "Assigned": True},
            "Volunteer lost return intent or saved a deleted destination")
    lines = (folder / "game.log").read_text().splitlines()
    prefix = "BELL finished" if remove else "BELL"
    published = (folder / "player-package.json").exists()
    version = json.loads((folder / "probe/manifest.json").read_text())["Version"]
    legacy = published and tuple(map(int, version.split("."))) <= (0, 1, 0, 44)
    holding = ("Fire brigade · Holding 1 bucket of water for return." if legacy else
               "Fire brigade · Holding 1 bucket of water. Keep a path open to a Fire Bell or water tank with space.")
    if not legacy:
        require(lines.count("BELL pin=waiting model=True full=1 empty=0 visible=1") == 1,
                "Expected one visible blue bucket on the selected volunteer")
    require(lines.count(f"{prefix} held={worker} label={holding}") == 1,
            "Missing selected volunteer or incorrect holding status")
    require(intakes(before) == intakes(after), "Intake changed while holding a bucket")
    print("Volunteer kept one bucket without an active trip or destination", start, end)
    if remove:
        return
    check_receiving_bell(folder, worker, replacement=True)
    final, tick, _ = world(folder / "after.timber")
    destination, count = rack(final)
    bell = destination.split(":")[0]
    require(tick > end and not tanks(final) and count == 1 and intakes(final) == intakes(before),
            "Unexpected replacement water balance")
    require(lines.count(f"BELL replacement={bell} water=0") == 1 and
            lines.count(f"BELL returning={worker} label=Fire brigade · Returning 1 unused bucket of water.") == 1 and
            lines.count(f"BELL finished restored={worker} water=1") == 1, "Missing autonomous bucket return")
    actor = final[worker]["Components"]
    if not legacy:
        require(sum(line.startswith("BELL pin=deposited ") and line.endswith(" full=0 empty=0 visible=0")
                    for line in lines) == 1, "Bucket marker survived deposit")
    keeper = actor.get("Worker", {}).get("Workplace") == bell
    label = "Bell keeper · Calls volunteers from the bell." if keeper else ""
    require(lines.count(f"BELL deposited keeper={keeper} visible={keeper} label={label}") == 1,
            "Worker role after deposit disagrees with the save")
    require(not actor["Wildfire.BorrowedReturn"]["Assigned"] and "Wildfire.BorrowedDutyExecutor" not in actor,
            "Return assignment survived deposit")
    require_empty_equipment(final)
    print("Same volunteer delivered one water to the replacement bell", tick)


def intakes(entities):
    return {key: e["Components"] for key, e in entities.items() if e["Template"] == "Wildfire.NaturalWaterIntake"}


def require_empty_equipment(entities):
    require(not any(e["Components"].get("Inventory:Wildfire.WardenEquipment", {}).get("Storage", {}).get("Goods")
                    for e in entities.values()), "Water remains in equipment")


def check(folder, control=None):
    package = None
    if (folder / "player-package.json").exists():
        check_archive(folder)
        package = check_package(folder, "BellObserver")
        if control:
            check_archive(control)
            require(check_package(control, "BellObserver") == package, "Fire Bell package changed")
    elif control:
        require(not (control / "player-package.json").exists(), "Missing Fire Bell replay package")
    mode = (folder / "bell").read_text()
    if mode in ("remove", "held"):
        return check_held(folder, control, mode == "remove")
    if mode == "salvage":
        require(control and (control / "shore").exists(), "Expected a tank-free control")
        require((control / "after.timber").read_bytes() == (folder / "copy" / (folder.name + ".timber")).read_bytes(),
                "Wrong demolition input")
        require((folder / "game.log").read_text().splitlines().count("BELL finished salvage=1") == 1, "Salvage failed")
        final, _, _ = world(folder / "after.timber")
        require(not tanks(final) and not any(e["Template"] == "Wildfire.FireBell.Folktails" for e in final.values()),
                "Unexpected storage after demolition")
        print("Reloaded bell recovered one water on demolition")
        return
    resume = mode == "resume"
    require(mode in ("observe", "pause", "resume") and resume == (control is not None), "Wrong control")
    source = control or folder
    delivery = (source / "delivery").exists()
    paused = mode != "observe" and not delivery
    require((folder / "delivery").exists() == delivery, "Wrong delivery replay")
    log = (folder / "game.log").read_text()
    lines = [s for s in log.splitlines() if s.startswith("BELL change=")]
    fresh = (source / "fresh").exists()
    if fresh:
        origin = "saved_world" if resume else "new_world"
        require("wildfire_owned_runtime_initialized origin=" + origin in log, "Expected owned runtime")
        if not resume:
            require(len(lines) >= 2 and log.count("BELL fresh pine") == 1 and
                    "ready=True keeper=True burning=False" in lines[0] and
                    lines[1].startswith("BELL change=1 "), "Expected one cold start")
            lines = lines[1:]
    require(lines and "ready=True keeper=True burning=True" in lines[0], "No staffed incident")
    require(not any(error in log for error in ("Exception:", "Shader error", "BELL failed")), "Trial failed")
    if (folder / "workplace").exists():
        idle = ""
        duty = "Workers on fire brigade duty: 1 / 1"
        events = [line for line in log.splitlines() if line.startswith(("BELL workplace ", "BELL followed "))]
        expected_events = [
            f"BELL workplace before label={idle}", f"BELL workplace away label={duty}",
            "BELL followed workplace volunteer",
            f"BELL workplace return label={duty}", f"BELL workplace after label={idle}",
        ]
        if delivery:
            expected_events = expected_events[:2]
        require(mode == "observe" and events == expected_events, "Unexpected volunteer count or selection at the flag")
        for stage in (("before", "away") if delivery else ("before", "away", "return", "after")):
            require((folder / f"flag-{stage}.png").is_file(), f"Missing workplace frame {stage}")
    if (folder / "tower").exists():
        require("wildfire_bell_motion status=unavailable" not in log and
                f"ALARM verified settled={not paused} continued={paused}" in log, "Wrong alarm motion")
    phases = []
    for line in lines:
        step = (line.split("phase=")[1].split()[0], "loaded=True" in line)
        require(("owned=True" in line) == (step[0] != "Idle"), "Wrong native executor")
        if delivery:
            require("assigned=True paused=False" in line, "Lost the volunteer's job")
        elif resume:
            require("assigned=False paused=True" in line, "Volunteer returned to a paused flag")
        if not phases or phases[-1] != step:
            phases.append(step)
    expected = [("Idle", False), ("FetchingWater", False), ("AwaitingCredit", False), ("ApproachingFire", True)]
    if not paused:
        expected.append(("AwaitingApplication", True))
    expected.extend([("Returning", paused), ("Idle", False)])
    if resume and delivery:
        expected = expected[3:]
    elif resume:
        # TickReturn discards the saved route. A native need may run while
        # the full bucket awaits a fresh trip from the recovered binding.
        expected = [("Returning", True), ("Idle", False)]
        if ("Idle", True) in phases:
            expected[1:1] = [("Idle", True), ("Returning", True)]
        require("owned=True loaded=True assigned=False paused=True" in lines[0], "Wrong restored assignment")
    require(phases == expected, f"Unexpected worker sequence {phases}")
    require(log.count("BELL paused flag") == int(mode == "pause"), "Wrong pause count")
    require(log.count("BELL finished dead=False yieldRemoved=False") == 1, "Pine health or yield changed")

    if (folder / "gear").exists():
        require("wildfire_brigade_bucket status=unavailable" not in log and
                "wildfire_brigade_splash status=unavailable" not in log, "Bucket presentation failed")
        if (folder / "film").exists():
            require(mode == "observe" and len(list(folder.glob("pour-*.jpg"))) >= 12, "Missing film")
        if (folder / "gear").read_text().strip() == "review-pour":
            expected_pours = int(not paused)
            require(log.count(f"POUR verified count={expected_pours} cleared=True") == 1, "Unexpected splash")
        required = {"GEAR Idle bucket=False water=False", f"GEAR Returning bucket=True water={paused}"}
        if not resume:
            required.add("GEAR FetchingWater bucket=True water=False")
        if not paused:
            required.add("GEAR ApproachingFire bucket=True water=True")
        require(required <= set(log.splitlines()), "Missing visible bucket transition")
    original, start, initial = world(source / "copy" / (source.name + ".timber"), fresh)
    final, end, tree = world(folder / "after.timber")
    require(end == start + 25 and (fresh or (start == 841 and initial == [13224, 4872, 4872])), "Wrong fire checkpoint")
    (flag,) = [k for k,e in original.items() if e["Components"].get("Wildfire.FireBrigadeWorkplace", {}).get("Volunteers")]
    (worker,) = [k for k,e in original.items() if e["Components"].get("Worker", {}).get("Workplace") == flag]
    # Older recordings kept the bell selected. The volunteer camera logs
    # each stable phase against the actor selected from the restored save.
    check_receiving_bell(folder, worker)
    recovery = [line for line in log.splitlines() if line.startswith("BELL recovery ")]
    if recovery:
        require(resume and all(line.startswith(f"BELL recovery actor={worker} phase=") for line in recovery),
                "Return panel changed volunteers")
        observed = [line.split("phase=")[1].split()[0] for line in recovery]
        require("return" in observed and observed[-1] == "deposited", "Return panel never completed")
        for phase in set(observed):
            require(phase in ("holding", "return", "deposited") and (folder / f"recovery-{phase}.png").is_file(),
                    "Missing recovery frame")
    actor = final[worker]["Components"]
    require(final[flag]["Components"].get("PausableBuilding", {}).get("Paused", False) == paused, "Wrong flag state")
    require(not actor["Wildfire.BorrowedReturn"]["Assigned"] and "Wildfire.BorrowedDutyExecutor" not in actor,
            "Unfinished return")
    if paused:
        require(actor.get("Worker", {}).get("Workplace") != flag, "Paused worker still assigned")
        require(tree[0] >> 13 and (tree[0] >> 10) & 3 == 0, "Expected a burning dry pine")
    else:
        require(actor["Worker"]["Workplace"] == flag and
                actor["BehaviorManager"]["RunningBehavior"] == flag + ":WaitInsideIdlyWorkplaceBehavior",
                "Original work did not resume")
        # The cold-start pine burns one fuel before pickup. The legacy
        # incident starts with a different field and retains all eight.
        expected_base = 6919 if delivery else 6920
        require(tree == [expected_base, 4872, 4872], f"Expected a wet, cool pine, got {tree}")
    stock = tanks(original)
    shore = (source / "shore").exists()
    bell, returned = rack(original)
    require(returned == 0, "Bell already supplied")
    if shore:
        require(not stock, "Expected a tank-free trial")
        destination = bell
    else:
        require(sorted(stock.values()) == [18, 279], "Wrong opening stock")
        medium, = [k for k in stock if original[k]["Template"] == "MediumTank.Folktails"]
        destination = medium + ":Stockpile"
        stock[medium] += int(paused)
    if delivery:
        check_delivery(folder, source, log, worker, flag, destination, resume)
    if mode == "pause":
        check_checkpoint(folder, original, flag, worker, destination, log, start)
    if resume:
        compare_resume(folder, source, worker)
    require(tanks(final) == stock and rack(final) == (bell, int(shore and paused)), "Wrong water balance")
    require_empty_equipment(final)
    (intake,) = [e["Components"] for e in final.values() if e["Template"] == "Wildfire.NaturalWaterIntake"]
    require(not intake["Wildfire.NaturalWaterOwnership"]["Tainted"], "Tainted intake")
    print(mode, "verified at tick", end, "tanks", sum(stock.values()), "bell", rack(final)[1], "pine fuel", tree[0] & 15,
          "burning", tree[0] >> 13, "source", intake["BlockObject"]["Coordinates"])
    return package


def check_delivery(folder, source, log, worker, flag, destination, resume):
    saved, tick, tree = world(source / "delivery.timber")
    require(tree[0] >> 13 and tree[0] & 15 == 7, "Expected the burning pine at pickup")
    c = saved[worker]["Components"]
    task = c["Wildfire.BorrowedDutyExecutor"]
    require(loaded_volunteer(saved) == worker and not tanks(saved) and rack(saved) == (destination, 0),
            "Expected a single shore bucket in transit")
    require(c["Worker"]["Workplace"] == flag and not task["ReturnOnly"] and task["WaterSortie"]
            and task["Phase"] == 6 and task["FireCell"] == 21023 and task["Donor"] == flag
            and task["Bell"] + ":Wildfire.BucketReturns" == destination
            and c["Wildfire.BorrowedReturn"]["Assigned"] and c["Wildfire.BorrowedReturn"]["Destination"] == destination,
            "Wrong delivery intent or return destination")
    require(log.splitlines().count(f"BELL saved delivery at {tick}") == int(not resume), "Wrong delivery checkpoint")
    stages = ["ApproachingFire", "Returning", "Idle"]
    if not resume:
        check_alarm(folder, log)
        stages.insert(0, "FetchingWater")
    selected = [line.split(" label=")[0] for line in log.splitlines() if line.startswith("BELL delivery ")]
    require(selected == [f"BELL delivery actor={worker} phase={stage}" for stage in stages],
            "Lost selected volunteer or bucket state")
    require(all((folder / f"delivery-{stage}.png").is_file() for stage in stages), "Missing volunteer frame")


def compare_resume(folder, source, worker):
    checkpoint = source / ("delivery.timber" if (source / "delivery").exists() else "return.timber")
    require(checkpoint.read_bytes() == (folder / "copy" / (folder.name + ".timber")).read_bytes(), "Wrong restart")

    end, _, _ = world(source / "after.timber")
    restarted, _, _ = world(folder / "after.timber")
    require(tanks(end) == tanks(restarted) and rack(end) == rack(restarted), "Different deposits")
    require(end[worker]["Components"]["Wildfire.BorrowedReturn"] ==
            restarted[worker]["Components"]["Wildfire.BorrowedReturn"], "Recovery binding differs")

    def weather(file):
        return read_save(file)["Singletons"]["WindService"]

    reference = fields(read_save(source / "after.timber"))
    result = fields(read_save(folder / "after.timber"))
    require(reference[0] == result[0], "Different fire steps")
    counts = []
    for i, width in ((1, 2), (2, 4)):
        a, b = reference[i], result[i]
        require(len(a) == len(b), "Different grids")
        counts.append(sum(a[j:j+width] != b[j:j+width] for j in range(0, len(a), width)))
    print("Differing fire and transport cells", counts)
    if (source / "steady").exists():
        winds = [weather(file) for file in (source / "copy" / (source.name + ".timber"), checkpoint,
                                            source / "after.timber", folder / "after.timber")]
        require(all(w == winds[0] for w in winds) and winds[0]["NextWindChangeTime"] == 4, "Wind changed")
        incoming = (folder / "incoming").exists() and (source / "fresh").exists()
        if ((source / "delivery").exists() or incoming) and counts[0]:
            require(counts[1] == 0, "Transport field changed on replay")
            check_growth((world(checkpoint)[0], fields(read_save(checkpoint))[1]),
                         (end, reference[1]), (restarted, result[1]), incoming=incoming)
        else:
            require(counts == [0, 0], "Fire or transport field changed in steady wind")
    else:
        print("Free weather run. Field equality is diagnostic only. Final wind matched",
              weather(source / "after.timber") == weather(folder / "after.timber"))

    require(intakes(world(checkpoint)[0]) == intakes(end) == intakes(restarted),
            "Intake ownership or water credit changed")
    print("Restored intake ownership and water credit match")


if __name__ == "__main__":
    check(*(Path(arg) for arg in sys.argv[1:]))
