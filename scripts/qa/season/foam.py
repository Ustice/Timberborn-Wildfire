"""A single paid foam nozzle followed by the same worker's real water tank."""
import re
import sys
from dataclasses import dataclass
from pathlib import Path

from check import Reading, check_archive, digest, observed_steps, require
from district import world
from ironfire import audit_day


def charges(path):
    return cartridge_balance(world(path)["Entities"])


def cartridge_balance(entities):
    primed = []
    stations = []
    for entity in entities:
        c = entity["Components"]
        if "Wildfire.WardenSprayer" in c:
            require(c["Wildfire.WardenSprayer"] == {"Primed": True}, "Bad nozzle")
            primed.append(entity["Id"])
        if entity["Template"] == "Wildfire.WardenStation.IronTeeth":
            goods = c.get("Inventory:Wildfire.WardenStation", {}).get("Storage", {}).get("Goods", [])
            stations.append(sum(g["Amount"] for g in goods if g["Good"] == "WildfireFoam"))
    foam, = stations
    return foam, primed


@dataclass(frozen=True)
class WardenCheckpoint:
    actor: str
    cargo: dict
    position: dict
    walk: dict | None
    elapsed: float

    @property
    def trip(self):
        return self.cargo[self.actor][0]

    @property
    def target(self):
        return self.trip["Cell"]


def loaded_warden(entities, primed):
    from grove import SITES, warden_cargo
    state = warden_cargo(entities)
    actor, = [key for key, (_, stock) in state.items() if stock == [{"Good": "Water", "Amount": 1}]]
    trip = state[actor][0]
    require(len(state) == 2 and trip and trip["Phase"] in ((2, 3, 4) if primed else (2, 3, 4, 6))
            and trip["Cell"] in SITES, "Unexpected Warden trip")
    require(cartridge_balance(entities) == (0, [actor] if primed else []), "Wrong cartridge balance")

    # A full tank and a saved target can outlive native ownership of the job.
    station, = state.keys() - {actor}
    worker, = [e["Components"] for e in entities if e["Id"] == actor]
    manager = worker.get("BehaviorManager", {})
    require(worker.get("Worker", {}).get("Workplace") == station and trip.get("Station") == station + ":WardenStation",
            "Warden and tank trip belong to different stations")
    require(manager.get("RunningExecutorId") == "WardenExecutor" and
            manager.get("RunningBehavior") == actor + ":WardenBehavior" and manager.get("ReturnToBehavior") is False,
            "Warden does not own the running job")
    return WardenCheckpoint(actor, state, worker["Character"]["Position"],
                            worker.get("Walker"), manager["RunningExecutorElapsedTime"])


def checkpoint(path, primed):
    return loaded_warden(world(path)["Entities"], primed)


def receipts(log):
    return re.findall(r'^wildfire_warden beaver=(\S+) phase=(Returning|Retargeting) cell=(\d+) status="(Foam|Water) applied"$', log, re.M)


def check_trip(log, actor, first, remaining, *, primed, ticks=None):
    sprays = receipts(log)
    # In-place follow-up can leave Retargeting before the panel refreshes.
    # Count the commitments, then check the loaded worker between them.
    if ticks is None:
        ticks = committed_ticks(log)
    require(len(sprays) == len(remaining) == len(ticks) == len(set(ticks)), "Wrong discharge count")
    require(sorted(int(s[2]) for s in sprays) == sorted(remaining), "Missed or repeated oak")
    require(all(s[0] == actor for s in sprays), "Worker changed")
    require(int(sprays[0][2]) == first, "First target changed")
    for n, (_, phase, _, kind) in enumerate(sprays):
        expected = ("Retargeting", "Foam") if n == 0 and primed else ("Returning", "Water")
        require((phase, kind) == expected, "Wrong spray or unexpected cartridge")
    if primed:
        start = log.index('status="Foam applied"')
        between = log[start:log.index('status="Water applied"')]
        states = re.findall(r"^WARDEN tick=\d+ .*?phase=(\w+) loaded=(\w+) ", between, re.M)
        require(any(phase == "AwaitingApplication" for phase, _ in states) and
                all(full == "True" and phase in ("Retargeting", "Approaching", "Applying", "AwaitingApplication")
                    for phase, full in states), "No second shot from the same tank")
    return [int(s[2]) for s in sprays]


def complete(folder):
    from grove import cargo, reserve
    end = folder / "end.timber"
    require(charges(end) == (0, []) and reserve(end, 5) == 5 and len(cargo(end)) == 1,
            "Unspent gear or incomplete refill")


def audit_fresh(folder, log):
    from grove import reserve, SITES
    require(charges(folder / "fire-597.timber") == (1, []) and log.count("FOAM supplied=1") == 1,
            "Expected a single cartridge")
    first, second = folder / "primed.timber", folder / "second.timber"
    loaded, follow_up = checkpoint(first, True), checkpoint(second, False)
    actor, target = loaded.actor, loaded.target
    require(actor == follow_up.actor and reserve(first, 5) == reserve(second, 5) == 4, "Equipment changed")
    if (folder / "foam-panel").exists():
        panels = re.findall(r"^FOAM_PANEL worker=(\S+) shots=(\d+) duty=(.+)$", log, re.M)
        require(panels == [(actor, "2", "Warden tank · 2 sprays with foam"),
                           (actor, "1", "Warden tank · 1 spray"),
                           (actor, "0", "Warden tank · Empty")], "Wrong selected Warden tank readings")
        first_shot = log.index('status="Foam applied"')
        second_shot = log.index('status="Water applied"')
        two, one, empty = [log.index(f"FOAM_PANEL worker={actor} shots={n} ") for n in (2, 1, 0)]
        require(two < first_shot < one < second_shot < empty, "Panel changed on the wrong discharge")
        require(all((folder / f"tank-{n}.png").stat().st_size for n in range(3)), "Missing Warden panel images")
    ticks = trip_ticks(folder, log)
    sites = check_trip(log, actor, target, SITES, primed=True, ticks=ticks)
    verify_impacts(folder, log, ticks, sites)
    require(sites[1] == follow_up.target, "Follow-up target changed")
    before, after = Reading(first, 128), Reading(second, 128)
    require(before.cells[target] >> 13 and not after.cells[target] >> 13 and
            (after.cells[target] >> 10 & 3) > 0, "Foam did not wet and quench the first oak")
    bubbles, = re.findall(r"^FOAM bubbles=(\d+)$", log, re.M)
    require(int(bubbles) >= 6 and (folder / "foam.png").stat().st_size > 0, "Missing foam impact")
    complete(folder)
    return sites


def batch_stock(path):
    from collections import Counter
    entities = world(path)["Entities"]
    machine, = [e["Components"] for e in entities if e["Template"] == "GreaseFactory.IronTeeth"]
    require(machine["Manufactory"]["CurrentRecipe"] == "WildfireFoam", "Wrong recipe")
    workshop = Counter({g["Good"]: g["Amount"] for g in
                        machine.get("Inventory:Manufactory", {}).get("Storage", {}).get("Goods", [])})
    total = Counter()
    for e in entities:
        for name, part in e["Components"].items():
            if name.startswith("Inventory:"):
                for good in part.get("Storage", {}).get("Goods", []):
                    total[good["Good"]] += good["Amount"]
        held = e["Components"].get("GoodCarrier", {}).get("CarriedGood", {}).get("GoodAmount", {})
        if held:
            total[held["Good"]] += held["Amount"]
    return workshop, total, machine["Manufactory"]


def trip_ticks(folder, log):
    if not (folder / "player-package.json").exists():
        return committed_ticks(log)
    return committed_ticks(log, player_steps={tick for _, tick in observed_steps(folder, log)})


def committed_ticks(log, *, player_steps=None):
    # Retargeting can finish in the very same rendered frame. Use the
    # completed dispatch containing the commitment, independent of panel updates.
    ticks = []
    pending = False
    previous = None
    for line in log.splitlines():
        if line.startswith("wildfire_warden beaver=") and line.endswith(' applied"'):
            require(not pending, "Two commitments in one Warden step")
            pending = True
        # Packaged builds omit per-step logging. Only attribute a receipt
        # between two adjacent field samples on the audited player clock.
        if player_steps is not None and line.startswith("INCIDENT tick="):
            current = int(line.split()[1].split("=")[1])
            if pending:
                require(previous == current - 1 and current in player_steps, "Unconfirmed player discharge")
                ticks.append(current)
                pending = False
            previous = current
        if pending and player_steps is None and line.startswith("wildfire_timberborn_runtime_dispatched "):
            ticks.append(int(re.search(r" tick=(\d+) ", line)[1]))
            pending = False
    require(not pending, "Orphaned discharge")
    return ticks


def verify_tanks(log, shots, ticks):
    # Through depletion the station starts with five water, plus four
    # cartridges. Every fitted cartridge must lead to exactly one foam shot.
    # A worker can return the remaining water if a second target disappears.
    require(len(shots) == len(ticks) and len({s[0] for s in shots}) == 1, "Unmatched worker or shot")
    rows = re.findall(r"^WARDEN tick=(\d+) staff=1 stock=(\d+) fetching=False phase=(\w+) "
                      r"loaded=(\w+) reason=(\w+) ", log, re.M)
    foam = water = 0
    needs_water = False
    for i, (tick, (_, phase, _, kind)) in enumerate(zip(ticks, shots)):
        if kind == "Foam":
            require(phase == "Retargeting" and foam < 4 and water < 5, "Invalid foam commitment")
            if needs_water:
                between = [(int(stock), state, full, reason) for step, stock, state, full, reason in rows
                           if ticks[i-1] <= int(step) < tick]
                retreat = next((j for j, (stock, state, full, reason) in enumerate(between)
                                if stock == 4-water and state == "Returning" and full == "True" and
                                reason in ("TargetUnavailable", "TargetGone", "NoSafeFire", "NoFire")), None)
                require(retreat is not None and any(stock == 5-water and state == "Fetching" and full == "False"
                        for stock, state, full, _ in between[retreat+1:]), "No verified return between foam trips")
            foam += 1
            needs_water = True
        else:
            require(phase == "Returning" and (needs_water or foam == 4), "Unexpected plain spray")
            water += 1
            needs_water = False
        if water <= 5:
            require(any(int(t) == tick and int(stock) == 5-water-int(needs_water) and full == str(needs_water)
                        for t, stock, _, full, _ in rows), "Unexpected station or equipment balance")
    require(foam == 4 and water >= 5 and not needs_water, "Did not exercise depletion")


def verify_impacts(folder, log, ticks, sites):
    from delivery import apply_frame
    require(len(ticks) == len(sites) > 0, "Unmatched discharge")
    previous = None
    steps = dict(zip(ticks, sites))
    require(len(steps) == len(sites), "Unobserved discharge")
    cells = [0] * (128*128*33)
    with (folder / "fire-cells.bin").open("rb") as trace:
        for t in map(int, re.findall(r"^INCIDENT tick=(\d+) ", log, re.M)):
            if t in steps:
                require(previous == t - 1, "Missing pre-spray frame")
                require(0 <= steps[t] < len(cells) and cells[steps[t]] >> 13, "No flame before spray")
                require(cells[steps[t]] & 15, "Spent target before spray")
            apply_frame(trace, cells, t)
            previous = t
            if t in steps:
                cell = cells[steps.pop(t)]
                require(not cell >> 13 and (cell >> 10 & 3), "No wet impact")
        require(not trace.read(1), "Unreported cell trace data")
    require(not steps, "Missing spray frame")


def audit_batch(folder, log, hit):
    require("FOAM supplied=" not in log and log.count("FOAM ash=10") == 1, "Unexpected starter goods")
    stopped = (folder / "game.log").read_text().partition("SEASON finished day=217")[2]
    require("wildfire_timberborn_runtime_unloaded" in stopped and "GarbageCollector disposing of ComputeBuffer" not in stopped
            and "First uncaught exception" not in stopped, "Incomplete runtime teardown")
    received, total, machine = batch_stock(folder / "received.timber")
    # Finishing the native tick can start the recipe before the ZIP is written.
    # Require the actual stock reading before that tick in either case.
    delivery = re.search(r"^FOAM_WORK flag=0 ash=10 water=(\d+) workers=\d+ made=0 badwater=0 stored=0$",
                         log.partition("SEASON received ")[0], re.M)
    require(delivery and total["WildfireFoam"] == 0, "Missing delivery to Grease Factory")
    if machine["IngredientsConsumed"]:
        require(total["ContaminatedAsh"] == 0 and machine["ProductionProgress"] > 0 and
                int(delivery[1]) == received["Water"] + 1, "Unaccounted ingredients")
    else:
        require(total["ContaminatedAsh"] == received["ContaminatedAsh"] == 10, "Missing stored ingredients")
    made, total, _ = batch_stock(folder / "separated.timber")
    require(total["WildfireFoam"] == made["WildfireFoam"] == 4 and total["ContaminatedAsh"] == 0 and
            made["Badwater"] == 1, "Incorrect production")
    require(charges(folder / "stocked.timber")[0] > 0, "No foam delivered")
    at_burn = folder / f"fire-{hit}.timber"
    require(charges(at_burn) == (4, []), "Incomplete station reserve")
    shots = receipts(log)
    # Additional targets, including reignited cells, can be legitimate.
    # Require each discharge to strike current flame and leave a wet cell.
    ticks = committed_ticks(log)
    verify_tanks(log, shots, ticks)
    sites = [int(s[2]) for s in shots]
    verify_impacts(folder, log, ticks, sites)
    _, final, _ = batch_stock(folder / "end.timber")
    require(charges(folder / "end.timber") == (0, []) and final["WildfireFoam"] == 0 and
            final["ContaminatedAsh"] == 0, "Incorrect cartridge balance at dawn")
    print("One batch, four foam applications and", len(sites)-4, "water applications")
    return sites


def parent(previous):
    check_archive(previous)
    require((previous / "warden-foam").read_text() == "1", "Wrong trial")
    audit_fresh(previous, (previous / "game.log").read_text())


def reload(folder, previous):
    from grove import SITES
    check_archive(folder)
    stage = (folder / "foam-reload").read_text()
    require(stage in ("primed", "second"), "Wrong checkpoint")
    source = previous / (stage + ".timber")
    require(digest(source) == digest(folder / "copy" / (folder.name + ".timber")), "Input changed")
    opening = folder / "opening.timber"
    before, after = Reading(source, 128), Reading(opening, 128)
    require(before.time - after.time in (0, 1) and (before.tick, before.phase, before.cells, before.air,
            before.water, before.beavers) == (after.tick, after.phase, after.cells, after.air,
            after.water, after.beavers), "State changed on reload")
    primed = stage == "primed"
    saved = checkpoint(source, primed)
    require(saved == checkpoint(opening, primed), "Load changed Warden job, movement or stock")
    log, frames = audit_day(folder, opening, 216, 3, after.tick, after.tick)
    require("FOAM supplied" not in log and "GROVE tick=" not in log and not frames[max(frames)][0],
            "Repeated preparation or unfinished burn")
    remaining = [i for i in SITES if before.cells[i] >> 13]
    require(len(remaining) == (5 if stage == "primed" else 4), "Unexpected fires at load")
    ticks = trip_ticks(folder, log)
    sites = check_trip(log, saved.actor, saved.target, remaining, primed=primed, ticks=ticks)
    verify_impacts(folder, log, ticks, sites)
    print("Reloaded", stage, "native tick offset", after.time-before.time, "verified wet impacts", sites)
    complete(folder)


if __name__ == "__main__":
    if sys.argv[1] == "tick":
        print(Reading(Path(sys.argv[2]), 128).tick)
    else:
        {"parent": parent, "reload": reload}[sys.argv[1]](*map(Path, sys.argv[2:]))
