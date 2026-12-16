"""Check normal work alongside a harvest interrupted by fire."""
from pathlib import Path
import re
import sys

from check import Reading, check_archive, check_player, digest, observed_steps, require
from cooling import check_elapsed, decode, projection
from factory import read_world
from midgame import SOURCE


def entities(path):
    return {e["Id"]: e["Components"] for e in read_world(path)["Entities"]}


FARM = "079fa0beb546e40b3ddbdcddc1c68b6d695b963033d714d7d67f0298b1796879"
OAKS = {(82, 42, 5): "hit", (81, 43, 5): "other"}
CROPS = {(69, 74, 16): "hit", (70, 68, 16): "other", (68, 66, 16): "walking"}


def jobs(before, farm):
    sites = CROPS if farm else OAKS
    good = "Kohlrabi" if farm else "Log"
    result = {}
    for worker, parts in before.items():
        if "YielderRemover" not in parts:
            continue
        claim = parts["YielderRemover"]
        tree, family = claim["ReservedYielder"].split(":")
        site = before[tree]["BlockObject"]["Coordinates"]
        label = sites[site["X"], site["Y"], site["Z"]]
        require(family == "Cuttable" and claim["ReservedYield"] == dict(Good=good, Amount=2)
                and parts["GoodReserver"]["CapacityReservation"]["GoodAmount"] == claim["ReservedYield"]
                and parts["BehaviorManager"]["RunningExecutorId"] == ("WalkToReservableExecutor" if label == "walking" else "RemoveYieldExecutor"),
                "Expected an active two-unit harvest with a matching destination")
        require(label not in result, "Two workers own the same harvest")
        result[label] = worker, tree
    require(set(result) == set(sites.values()), "Missing active neighbors")
    return result


def check_spent(before, spent, pair):
    for label in pair.keys() - {"other"}:
        worker, tree = pair[label]
        require(not spent[worker].get("YielderRemover") and not spent[worker].get("GoodReserver", {}).get("CapacityReservation")
                and not spent[worker].get("GoodCarrier"), "Exhausted plant still promises goods or storage")
        plant = spent[tree]
        good = before[worker]["YielderRemover"]["ReservedYield"]["Good"]
        require(plant["Yielder:Cuttable"]["Yield"] == dict(Good=good, Amount=0)
                and plant["LivingNaturalResource"]["IsDead"] and not plant.get("Inventory:GoodStack"),
                "Exhausted plant retained yield or loose material")
    neighbor, other = pair["other"]
    require(all(spent[neighbor][key] == before[neighbor][key] for key in ("YielderRemover", "GoodReserver"))
            and spent[other] == before[other], "Neighbor's tree or delivery changed")


def audit_grain(folder, log, observed, end, dry):
    for stage, stock in (("opening", 48), ("room", 42)):
        farm, = [c for c in entities(folder/f"{stage}.timber").values()
                 if c.get("BlockObject", {}).get("Coordinates") == dict(X=60, Y=45, Z=5)
                 and "Inventory:SimpleOutputInventory" in c]
        goods = farm["Inventory:SimpleOutputInventory"]["Storage"]["Goods"]
        require([g["Amount"] for g in goods if g["Good"] == "Wheat"] == [stock], "Unexpected wheat stock")
    claim = Reading(folder/"claim.timber", 128)
    (cell, tick), = re.findall(r"^HARVEST wheat cell=(\d+) step=(\d+)$", log, re.M)
    origin = int(cell)
    require(int(tick) == claim.tick and end.tick == claim.tick+48, "Unexpected harvest window")
    actors = entities(claim.path)
    offer = dict(Good="Wheat", Amount=3)
    (worker_id, worker), = [(key, c) for key, c in actors.items()
                            if c.get("YielderRemover", {}).get("ReservedYield") == offer]
    plant = worker["YielderRemover"]["ReservedYielder"].split(":")[0]
    site = actors[plant]["BlockObject"]["Coordinates"]
    require(worker["GoodReserver"]["CapacityReservation"]["GoodAmount"] == offer
            and origin == site["X"] + 128 * (site["Y"] + 128 * site["Z"])
            and worker["BehaviorManager"]["RunningExecutorId"] == "WalkToReservableExecutor",
            "Spark missed the reserved wheat")
    empty = entities(folder/"empty.timber")
    require(plant not in empty and all(c.get("YielderRemover", {}).get("ReservedYielder")
                                       != plant + ":Cuttable" for c in empty.values()),
            "Depleted wheat or its original claim survived")
    if dry:
        reassigned = empty[worker_id]
        require(not reassigned.get("GoodCarrier")
                and reassigned.get("YielderRemover", {}).get("ReservedYield") == offer
                and reassigned["YielderRemover"]["ReservedYielder"].split(":")[0] in empty,
                "Expected an unpaid worker heading to a different live wheat plant")
    fields = decode((folder/"cooling.bin").read_bytes())
    require(list(fields) == [step for _, step in observed] and fields[end.tick] == projection(end),
            "Field history disagrees with saved state")
    require(not projection(claim) and claim.cells[origin] & 15 and claim.cells[origin] >> 10 & 3,
            "Expected a clean field and damp wheat")
    burning = [t for t, cells in fields.items() if origin in cells and cells[origin][0] >> 13 and cells[origin][0] & 15]
    completed = re.findall(r"^HARVEST completed=wheat paid=(-?\d+) remaining=(-?\d+)$", log, re.M)
    print("Wheat reserved", claim.tick, "cell", origin, "flames", burning, "harvest", completed)
    require(bool(burning) == dry, "Unexpected ignition")
    require(completed == ([] if dry else [("3", "0")]), "Unexpected harvest after spark")


def audit(folder, source):
    check_archive(folder)
    kit = check_player(folder)
    mode = (folder/"factory-day").read_text()
    farm = mode.startswith("farm-")
    resume = mode.endswith("-resume")
    require(re.fullmatch(r"(farm|harvest)-(control|burn|resume)|grain-(dry|spark)", mode)
            and digest(source) == digest(folder/"copy"/(folder.name+".timber")), "Wrong harvest setup")
    log = (folder/"game.log").read_text()
    require("HARVEST finished" in log and not re.search(
        r"SEASON failed|Exception:|Shader error|^wildfire_\w+_failed ", log, re.M), "Native failure")
    opening, end = [Reading(folder/file, 128) for file in ("opening.timber", "end.timber")]
    anchor, tick, duration = (221*768+79, 2874, 48) if farm else (452*768+351, 0, 12)
    require(opening.tick == tick and opening.time == anchor, "Wrong harvest clock")
    observed = observed_steps(folder, log)
    check_elapsed(opening, end, observed)
    if mode.startswith("grain-"):
        require(digest(source) == SOURCE, "Unexpected farm")
        return audit_grain(folder, log, observed, end, mode == "grain-dry")
    require(end.tick == tick + duration, "Unexpected end of harvest")
    before = entities(opening.path)
    if resume:
        check_archive(source.parent)
        require(check_player(source.parent) == kit and source.name == "spent.timber", "Wrong restart")
        require((source.parent/"factory-day").read_text() == mode.replace("resume", "burn"), "Wrong burn fixture")
        original = entities(source.parent/"opening.timber")
        pair = jobs(original, farm)
        check_spent(original, before, pair)
    else:
        require(digest(source) == (FARM if farm else SOURCE), "Unexpected harvest source")
        pair = jobs(before, farm)
        if mode == "farm-burn":
            require(all(f"HARVEST crop={label} result=Applied loss=2" in log for label in ("hit", "walking")),
                    "Missing crop losses")
        if mode == "harvest-burn":
            require("HARVEST death=Applied stump=Applied" in log, "Missing terminal burn")
        if mode.endswith("-burn"):
            check_spent(before, entities(folder/"spent.timber"), pair)
    results = sorted(re.findall(r"^HARVEST completed=(\w+) paid=(-?\d+) remaining=(-?\d+)$", log, re.M))
    expected = sorted(pair) if mode.endswith("-control") else ["other"]
    require(results == [(label, "2", "0") for label in expected], "Missing, repeated or overdrawn harvest")
    after = entities(end.path)
    for worker, plant in pair.values():
        claim = after[worker].get("YielderRemover", {}).get("ReservedYielder", "")
        require(not claim.startswith(plant + ":"), "Worker still assigned to original plant")
    print(mode, "paid", results, "steps", end.tick-opening.tick)


if __name__ == "__main__":
    audit(*map(Path, sys.argv[1:]))
