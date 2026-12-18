"""Match actual worker transitions to native end-of-trial saves. Never export the saves."""
import base64
import json
import struct
import sys
import zipfile
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "field"))
from player_receipt import check_archive, check_package


def require(ok, message):
    if not ok:
        raise ValueError(message)


def world(file):
    with zipfile.ZipFile(file) as archive:
        data = json.loads(archive.read("world.json"))
    entities = {e["Id"]: e for e in data["Entities"]}
    require(len(entities) == len(data["Entities"]), "Duplicate entity")
    fire = data["Singletons"]["WildfireRuntime"]["Snapshot"].splitlines()[1].split("\t")
    require(fire[:4] == ["FIRE", "100", "50", "23"], "Unexpected grid")
    cells = base64.b64decode(fire[5], validate=True)
    require(len(cells) == 230000, "Incomplete fire field")
    return entities, int(fire[4]), [struct.unpack_from("<H", cells, 2*i)[0] for i in (21023, 26023, 31023)]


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


def check_checkpoint(folder, original, flag, worker, destination, log):
    saved, tick, _ = world(folder / "return.timber")
    require(841 < tick < 866 and log.splitlines().count(f"BELL saved return at {tick - 841}") == 1, "Wrong return checkpoint")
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
    require(lines.count(f"{prefix} held={worker} label=Fire brigade · Holding 1 bucket of water for return.") == 1,
            "Missing selected volunteer or incorrect holding status")
    require(intakes(before) == intakes(after), "Intake changed while holding a bucket")
    print("Volunteer kept one bucket without an active trip or destination", start, end)
    if remove:
        return
    final, tick, _ = world(folder / "after.timber")
    destination, count = rack(final)
    bell = destination.split(":")[0]
    require(tick > end and not tanks(final) and count == 1 and intakes(final) == intakes(before),
            "Unexpected replacement water balance")
    require(lines.count(f"BELL replacement={bell} water=0") == 1 and
            lines.count(f"BELL returning={worker} label=Fire brigade · Returning 1 unused bucket of water.") == 1 and
            lines.count(f"BELL finished restored={worker} water=1") == 1, "Missing autonomous bucket return")
    actor = final[worker]["Components"]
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
    paused = mode != "observe"
    source = control or folder
    log = (folder / "game.log").read_text()
    lines = [s for s in log.splitlines() if s.startswith("BELL change=")]
    require(lines and "ready=True keeper=True burning=True" in lines[0], "No staffed incident")
    require(not any(error in log for error in ("Exception:", "Shader error", "BELL failed")), "Trial failed")
    if (folder / "tower").exists():
        require("wildfire_bell_motion status=unavailable" not in log and
                f"ALARM verified settled={not paused} continued={paused}" in log, "Wrong alarm motion")
    phases = []
    for line in lines:
        step = (line.split("phase=")[1].split()[0], "loaded=True" in line)
        require(("owned=True" in line) == (step[0] != "Idle"), "Wrong native executor")
        if resume:
            require("assigned=False paused=True" in line, "Volunteer returned to a paused flag")
        if not phases or phases[-1] != step:
            phases.append(step)
    expected = [("Idle", False), ("FetchingWater", False), ("AwaitingCredit", False), ("ApproachingFire", True)]
    if not paused:
        expected.append(("AwaitingApplication", True))
    expected.extend([("Returning", paused), ("Idle", False)])
    if resume:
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
    original, start, initial = world(source / "copy" / (source.name + ".timber"))
    final, end, tree = world(folder / "after.timber")
    require(start == 841 and end == 866 and initial == [13224, 4872, 4872], "Wrong fire checkpoint")
    (flag,) = [k for k,e in original.items() if e["Components"].get("Wildfire.FireBrigadeWorkplace", {}).get("Volunteers")]
    (worker,) = [k for k,e in original.items() if e["Components"].get("Worker", {}).get("Workplace") == flag]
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
        require(tree == [6920, 4872, 4872], "Expected a wet, cool pine with all fuel intact")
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
    if mode == "pause":
        check_checkpoint(folder, original, flag, worker, destination, log)
    if resume:
        compare_resume(folder, source, worker)
    require(tanks(final) == stock and rack(final) == (bell, int(shore and paused)), "Wrong water balance")
    require_empty_equipment(final)
    (intake,) = [e["Components"] for e in final.values() if e["Template"] == "Wildfire.NaturalWaterIntake"]
    require(not intake["Wildfire.NaturalWaterOwnership"]["Tainted"], "Tainted intake")
    print(mode, "verified at tick", end, "tanks", sum(stock.values()), "bell", rack(final)[1], "pine fuel", tree[0] & 15,
          "burning", tree[0] >> 13, "source", intake["BlockObject"]["Coordinates"])


def compare_resume(folder, source, worker):
    checkpoint = source / "return.timber"
    require(checkpoint.read_bytes() == (folder / "copy" / (folder.name + ".timber")).read_bytes(), "Wrong restart")

    end, _, _ = world(source / "after.timber")
    restarted, _, _ = world(folder / "after.timber")
    require(tanks(end) == tanks(restarted) and rack(end) == rack(restarted), "Different deposits")
    require(end[worker]["Components"]["Wildfire.BorrowedReturn"] ==
            restarted[worker]["Components"]["Wildfire.BorrowedReturn"], "Recovery binding differs")

    def weather(file):
        with zipfile.ZipFile(file) as archive:
            return json.loads(archive.read("world.json"))["Singletons"]["WindService"]

    def fields(file):
        with zipfile.ZipFile(file) as archive:
            snapshot = json.loads(archive.read("world.json"))["Singletons"]["WildfireRuntime"]["Snapshot"]
        return snapshot.splitlines()[1].split("\t")

    reference = fields(source / "after.timber")
    result = fields(folder / "after.timber")
    require(len(reference) == len(result) == 7 and reference[:5] == result[:5], "Different steps or grids")
    counts = []
    for i, width in ((5, 2), (6, 4)):
        a, b = (base64.b64decode(row[i], validate=True) for row in (reference, result))
        require(len(a) == len(b) == 115000 * width, "Incomplete field")
        counts.append(sum(a[j:j+width] != b[j:j+width] for j in range(0, len(a), width)))
    print("Differing fire and transport cells", counts)
    if (source / "steady").exists():
        winds = [weather(file) for file in (source / "copy" / (source.name + ".timber"), checkpoint,
                                            source / "after.timber", folder / "after.timber")]
        require(all(w == winds[0] for w in winds) and winds[0]["NextWindChangeTime"] == 4, "Wind changed")
        require(counts == [0, 0], "Fire or transport field changed in steady wind")
    else:
        print("Free weather run. Field equality is diagnostic only. Final wind matched",
              weather(source / "after.timber") == weather(folder / "after.timber"))

    require(intakes(world(checkpoint)[0]) == intakes(end) == intakes(restarted),
            "Intake ownership or water credit changed")
    print("Restored intake ownership and water credit match")


if __name__ == "__main__":
    check(*(Path(arg) for arg in sys.argv[1:]))
