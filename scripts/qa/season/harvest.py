"""Check normal work alongside a harvest interrupted by fire."""
from pathlib import Path
import re
import sys

from check import Reading, check_archive, check_player, digest, observed_steps, require
from cooling import decode, projection
from fire_clock import check_clock, check_elapsed
from midgame import SOURCE
from rebuild import world


def components(rows):
    return {key: row["Components"] for key, row in rows.items()}


def entities(path):
    return components(world(path)[1])


FARM = "079fa0beb546e40b3ddbdcddc1c68b6d695b963033d714d7d67f0298b1796879"
OAKS = {(82, 42, 5): "hit", (81, 43, 5): "other"}
CROPS = {(69, 74, 16): "hit", (70, 68, 16): "other", (68, 66, 16): "walking"}


def check_offer(worker, offer):
    """The three pinned native workplaces book a fixed transfer to their own output."""
    workplace = worker["Worker"]["Workplace"]
    slot = {"Inventory": workplace + ":SimpleOutputInventory", "GoodAmount": offer,
            "FixedAmount": True, "ConsumeGood": False}
    require(worker.get("YielderRemover", {}).get("ReservedYield") == offer and
            worker.get("GoodReserver") == {"CapacityReservation": slot} and not worker.get("GoodCarrier"),
            "Expected an unpaid harvest with matching delivery space")
    return workplace


def released(worker):
    return not any(worker.get(key) for key in ("YielderRemover", "GoodReserver", "GoodCarrier"))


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
        check_offer(parts, dict(Good=good, Amount=2))
        executor = "WalkToReservableExecutor" if label == "walking" else "RemoveYieldExecutor"
        require(family == "Cuttable" and parts["BehaviorManager"]["RunningExecutorId"] == executor,
                "Expected an active two-unit harvest")
        require(label not in result, "Two workers own the same harvest")
        result[label] = worker, tree
    require(set(result) == set(sites.values()), "Missing active neighbors")
    return result


def check_spent(before, spent, pair):
    for label in pair.keys() - {"other"}:
        worker, tree = pair[label]
        require(released(spent[worker]), "Exhausted plant still promises goods or storage")
        plant = spent[tree]
        good = before[worker]["YielderRemover"]["ReservedYield"]["Good"]
        require(plant["Yielder:Cuttable"]["Yield"] == dict(Good=good, Amount=0)
                and plant["LivingNaturalResource"]["IsDead"] and not plant.get("Inventory:GoodStack"),
                "Exhausted plant retained yield or loose material")
    neighbor, other = pair["other"]
    require(all(spent[neighbor][key] == before[neighbor][key] for key in ("YielderRemover", "GoodReserver"))
            and not spent[neighbor].get("GoodCarrier") and spent[other] == before[other],
            "Neighbor's tree or delivery changed")


def check_restart(saved, opened):
    fire, before = saved
    restored, after = opened
    require(fire == restored, "Fire changed on paused harvest reload")
    require(before.keys() == after.keys(), "Native entities changed on paused harvest reload")

    def material(entity):
        # Watering and character poses can refresh during load.
        jobs = ("Worker", "YielderRemover", "GoodReserver", "GoodCarrier")
        return entity["Template"], {k: v for k, v in entity["Components"].items()
                                    if k.startswith(("Inventory:", "Yielder:")) or k in jobs}

    require(all(material(before[k]) == material(after[k]) for k in before),
            "Native harvest or stock changed on paused reload")


def wheat_job(rows, worker_id):
    worker = rows[worker_id]["Components"]
    workplace = check_offer(worker, dict(Good="Wheat", Amount=3))
    plant, family = worker["YielderRemover"]["ReservedYielder"].split(":")
    require(family == "Cuttable" and rows[plant]["Template"] == "Wheat"
            and not rows[plant]["Components"].get("LivingNaturalResource", {}).get("IsDead")
            and worker["BehaviorManager"]["RunningExecutorId"] == "WalkToReservableExecutor",
            "Expected a worker heading to live wheat")
    return workplace, plant


def check_wheat_handoff(actors, empty, origin, dry):
    worker, = [key for key, entity in actors.items()
               if entity["Components"].get("YielderRemover", {}).get("ReservedYield") == dict(Good="Wheat", Amount=3)]
    workplace, plant = wheat_job(actors, worker)
    site = actors[plant]["Components"]["BlockObject"]["Coordinates"]
    require(actors[workplace]["Components"]["BlockObject"]["Coordinates"] == dict(X=60, Y=45, Z=5)
            and origin == site["X"] + 128 * (site["Y"] + 128 * site["Z"]), "Spark missed the reserved wheat")
    require(plant not in empty and all(e["Components"].get("YielderRemover", {}).get("ReservedYielder")
                                       != plant + ":Cuttable" for e in empty.values()),
            "Depleted wheat or its original claim survived")
    if dry:
        next_workplace, _ = wheat_job(empty, worker)
        require(next_workplace == workplace, "Reassigned worker changed farms")
    else:
        require(released(empty[worker]["Components"]), "Paid wheat job still holds a claim or cargo")


def check_receipts(mode, log):
    """Terminal actions run while paused. Only normal work can pay out afterwards."""
    require(not re.search(r"SEASON failed|Exception:|Shader error|^wildfire_\w+_failed ", log, re.M), "Native failure")
    receipts = re.findall(r"^HARVEST ((?:crop|death|completed|finished)\b.*)$", log, re.M)
    losses = {
        "farm-burn": ["crop=hit result=Applied loss=2", "crop=walking result=Applied loss=2"],
        "harvest-burn": ["death=Applied stump=Applied"],
    }.get(mode, [])
    require(receipts and receipts[-1] == "finished", "Missing harvest finish")
    require(receipts[:len(losses)] == losses, "Missing or incorrect burn receipts")

    # Neighboring workers can finish in either order. Each can be paid only once.
    labels = {
        "farm-control": CROPS.values(),
        "harvest-control": OAKS.values(),
        "grain-spark": ["wheat"],
        "grain-dry": [],
    }.get(mode, ["other"])
    amount = 3 if mode == "grain-spark" else 2
    expected = sorted(f"completed={label} paid={amount} remaining=0" for label in labels)
    payments = receipts[len(losses):-1]
    require(sorted(payments) == expected, "Unexpected burn or harvest payment")
    return payments


def check_wheat_steps(log, claim, empty, end, dry):
    """Track the original yielder even when a new plant occupies the same cell."""
    rows = [line for line in log.splitlines() if line.startswith("HARVEST step=")]
    # Early observers reported only the offer. The native save proves removal.
    require(rows, "Missing wheat observations")
    legacy = " yield=" in rows[0]

    def reading(reserved, offered, cuts):
        offer = f"yield={offered}" if legacy else f"offered={offered} empty={not reserved}"
        return (f"owes={reserved} cuts={cuts} {offer} loose=0 reserved={reserved} "
                f"completions={cuts} paid={3 * cuts}")

    pending = {reading(True, 3, 0)}
    if dry:
        pending.add(reading(True, 0, 0))  # Disabled before removal, still reserved.
    depleted = {reading(False, 0, 0 if dry else 1)}
    steps = []
    for line in rows:
        match = re.fullmatch(r"HARVEST step=(\d+) plant=wheat (.*)", line)
        require(match, "Invalid wheat observation")
        step, state = int(match[1]), match[2]
        require((steps[-1] if steps else claim) < step <= end, "Wheat observations out of order")
        steps.append(step)
        valid = pending if step < empty else depleted
        require(state in valid, f"Wheat disagrees with depletion or payment at step {step}")
    # The observer runs once per frame, so it can skip intermediate steps.
    require(steps[0] < empty < end and empty in steps and steps[-1] == end,
            "Missing wheat observation before, at or after depletion")


def check_wheat_fire(fields, claim, empty, origin, dry):
    require(fields[empty.tick] == projection(empty), "Field history disagrees with wheat depletion")
    cell = claim.cells[origin]
    require(not projection(claim) and fields.get(claim.tick) == {} and cell & 15 and cell >> 10 & 3,
            "Expected a clean field and damp wheat")
    burning = [t for t, cells in fields.items() if origin in cells and cells[origin][0] >> 13 and cells[origin][0] & 15]
    print("Wheat reserved", claim.tick, "cell", origin, "flames", burning)
    # A new plant at the same coordinates cannot prove the original caught fire.
    if dry:
        require(any(claim.tick < t < empty.tick for t in burning), "Reserved wheat did not ignite")
    else:
        require(not burning, "Damp wheat ignited")


def audit_grain(folder, log, observed, opening, end, dry):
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
    empty = Reading(folder/"empty.timber", 128)
    check_clock(opening, [claim, empty, end], observed)
    check_wheat_handoff(world(claim.path)[1], world(empty.path)[1], origin, dry)
    check_wheat_steps(log, claim.tick, empty.tick, end.tick, dry)
    fields = decode((folder/"cooling.bin").read_bytes())
    require(list(fields) == [step for _, step in observed] and fields[end.tick] == projection(end),
            "Field history disagrees with saved state")
    check_wheat_fire(fields, claim, empty, origin, dry)


def audit(folder, source):
    check_archive(folder)
    kit = check_player(folder)
    mode = (folder/"factory-day").read_text()
    farm = mode.startswith("farm-")
    resume = mode.endswith("-resume")
    require(re.fullmatch(r"(farm|harvest)-(control|burn|resume)|grain-(dry|spark)", mode)
            and digest(source) == digest(folder/"copy"/(folder.name+".timber")), "Wrong harvest setup")
    log = (folder/"game.log").read_text()
    paid = check_receipts(mode, log)
    opening, end = [Reading(folder/file, 128) for file in ("opening.timber", "end.timber")]
    anchor, tick, duration = (221*768+79, 2874, 48) if farm else (452*768+351, 0, 12)
    require(opening.tick == tick and opening.time == anchor, "Wrong harvest clock")
    observed = observed_steps(folder, log)
    if mode.startswith("grain-"):
        require(digest(source) == SOURCE, "Unexpected farm")
        audit_grain(folder, log, observed, opening, end, mode == "grain-dry")
        print(mode, paid)
        return
    check_elapsed(opening, end, observed)
    require(end.tick == tick + duration, "Unexpected end of harvest")
    opened = world(opening.path)
    before = components(opened[1])
    if resume:
        check_archive(source.parent)
        require(check_player(source.parent) == kit and source.name == "spent.timber", "Wrong restart")
        burn = mode.replace("resume", "burn")
        require((source.parent/"factory-day").read_text() == burn, "Wrong burn fixture")
        require(digest(source.parent/"copy"/(source.parent.name+".timber")) == (FARM if farm else SOURCE),
                "Unexpected burn source")
        check_receipts(burn, (source.parent/"game.log").read_text())
        check_restart(world(source), opened)
        original = entities(source.parent/"opening.timber")
        pair = jobs(original, farm)
        check_spent(original, before, pair)
    else:
        require(digest(source) == (FARM if farm else SOURCE), "Unexpected harvest source")
        pair = jobs(before, farm)
        if mode.endswith("-burn"):
            check_spent(before, entities(folder/"spent.timber"), pair)
    after = entities(end.path)
    for worker, plant in pair.values():
        claim = after[worker].get("YielderRemover", {}).get("ReservedYielder", "")
        require(not claim.startswith(plant + ":"), "Worker still assigned to original plant")
    print(mode, paid, "steps", end.tick-opening.tick)


if __name__ == "__main__":
    audit(*map(Path, sys.argv[1:]))
