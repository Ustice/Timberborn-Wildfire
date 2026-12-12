"""Match actual worker transitions to native end-of-trial saves. Never export the saves."""
import base64
import json
import struct
import sys
import zipfile
from pathlib import Path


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


def check(folder):
    mode = (folder / "bell").read_text()
    require(mode in ("observe", "pause"), "Unknown trial")
    paused = mode == "pause"
    log = (folder / "game.log").read_text()
    lines = [s for s in log.splitlines() if s.startswith("BELL change=")]
    require(lines and "ready=True keeper=True burning=True" in lines[0], "No staffed incident")
    phases = []
    for line in lines:
        step = (line.split("phase=")[1].split()[0], "loaded=True" in line)
        if not phases or phases[-1] != step:
            phases.append(step)
    expected = [("Idle", False), ("FetchingWater", False), ("AwaitingCredit", False), ("ApproachingFire", True)]
    if not paused:
        expected.append(("AwaitingApplication", True))
    expected.extend([("Returning", paused), ("Idle", False)])
    require(phases == expected, f"Unexpected worker sequence {phases}")
    require(log.count("BELL paused flag") == int(paused), "Wrong pause count")
    require(log.count("BELL finished dead=False yieldRemoved=False") == 1, "Pine health or yield changed")

    original, start, initial = world(folder / "copy" / (folder.name + ".timber"))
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
    require(sorted(stock.values()) == [18, 279], "Wrong opening stock")
    (medium,) = [k for k in stock if original[k]["Template"] == "MediumTank.Folktails"]
    stock[medium] += int(paused)
    require(tanks(final) == stock, "Wrong water balance")
    (intake,) = [e["Components"] for e in final.values() if e["Template"] == "Wildfire.NaturalWaterIntake"]
    require(not intake["Wildfire.NaturalWaterOwnership"]["Tainted"], "Tainted intake")
    print(mode, "verified at tick", end, "tank", stock[medium], "pine fuel", tree[0] & 15,
          "burning", tree[0] >> 13, "source", intake["BlockObject"]["Coordinates"])


if __name__ == "__main__":
    check(Path(sys.argv[1]))
