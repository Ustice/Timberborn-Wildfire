"""Follow loaded Fire Bell volunteers when the first bucket leaves another fire in reach."""
import sys
from pathlib import Path

from bell_resume import check_trace, crew
from check import Reading, check_player, digest, require
from delivery import coordinates
from district import duties, water_trips, workplaces, world
from incident import PINE, SEED, audit, rewrite_header, verify_advanced, wind, write_advanced

IGNITION = "06f1e85279a2f7148128fa16506e0c91947ab70652c54a92c10e26b2e340483d"
SPREAD_SEED = 3117146297


def reseed(data):
    return rewrite_header(data, 50, PINE.hit, SEED, tick=PINE.hit, new_seed=SPREAD_SEED)


def prepare(source, dest):
    require(digest(source) == IGNITION, "Expected the prepared crossing at ignition")
    write_advanced(source, dest, reseed)
    verify_advanced(source, dest, reseed)
    a, b = Reading(source), Reading(dest)
    require(a.seed == SEED and b.seed == SPREAD_SEED and
            (a.cells, a.air, a.phase, a.tick, a.time) == (b.cells, b.air, b.phase, b.tick, b.time),
            "Changed the ignition field or clock")
    require([i for i, word in enumerate(b.cells) if word >> 13] == [PINE.cell], "Wrong opening fire")


def loaded_at_handoff(rows, roster, first, second):
    # The next bucket must already belong to a different volunteer. No
    # withdrawal, abort, deposit or release can intervene before its throw.
    one, two = rows[first], rows[second]
    actor = two[1]
    require(one[1] != actor and one[1] in roster and actor in roster, "Changed volunteers")
    history = [row for row in rows[:second] if row[1] == actor]
    pickup = next((i for i, r in enumerate(history) if r[3] == "True"), None)
    require(pickup is not None and int(history[pickup][0]) < int(one[0]), "No earlier loaded approach")
    for row in history[pickup:]:
        require(row[2] in ("ApproachingFire", "AwaitingApplication") and
                row[3:8] == ("True", "True", "True", "-", "-"), "Lost the original loaded approach")
    return actor


def verify(folder, source):
    require(digest(source) == digest(folder / "copy" / (folder.name + ".timber")), "Different comparison input")
    require((folder / "bell-spread").read_text() == "seeded" and (folder / "district").read_text() == "rejoin",
            "Wrong crossing mode")
    check_player(folder)
    audit(folder, expected_seed=SPREAD_SEED)
    log = (folder / "game.log").read_text().partition("SEASON finished day=81")[0]
    require("DISTRICT mode=rejoin workplaces=13 opted=13" in log, "Changed workplaces")
    opening, before, handoff, end = (Reading(folder / name) for name in
                                      ("opening.timber", "fire-16330.timber", "handoff.timber", "end.timber"))
    require(all(wind(state.path) == wind(source) for state in (opening, before, handoff, end)), "Changed wind")
    roster, _, bell, keepers, donors = crew(before.path)
    original, staff, flags = workplaces(world(source)["Entities"])
    require((bell, keepers, donors) == (original["Id"], staff, flags), "Changed district")
    require(all(plan["FireCell"] == PINE.cell for plan, _, _ in roster.values()), "Different original targets")
    rows = duties(log)
    pours = water_trips(rows, world(end.path)["Entities"])
    shots = [i for i, r in enumerate(rows) if r[6] != "-"]
    require(len(shots) == len(pours) == 2, "Expected two paid throws")
    first, second = shots
    actor = loaded_at_handoff(rows, roster, first, second)
    receipts = [(PINE.hit + age, coordinates(point)) for age, point in pours]
    (hit, pine), (follow, other) = receipts
    require(pine == PINE.cell and other != pine and before.tick < hit == handoff.tick < follow,
            "Missing handoff between two targets")
    require(handoff.seed == SPREAD_SEED and (handoff.cells[pine] >> 10 & 3) and not handoff.cells[pine] >> 13
            and handoff.cells[other] >> 13 and handoff.cells[other] & 15, "No second fire at handoff")
    check_trace(folder, opening, end, dict(receipts), False, checkpoints=(before, handoff))
    components, = [e["Components"] for e in world(handoff.path)["Entities"] if e["Id"].replace("-", "") == actor]
    check_bucket(components, roster[actor], other)
    print("Verified two distinct paid throws", receipts)


def check_bucket(components, saved, other):
    trip = components["Wildfire.BorrowedDutyExecutor"]
    prior, recovery, _ = saved
    require(trip["Phase"] in (6, 7) and not trip["Cancel"] and trip["WaterSortie"] and
            not trip["ReturnOnly"] and trip["FireCell"] in (PINE.cell, other) and trip["Hours"] >= prior["Hours"] and
            all(prior[k] == trip[k] for k in ("Bell", "Donor", "Origin", "Approach", "Rerouted")),
            "Loaded worker changed trip or approach")
    require(components["Inventory:Wildfire.WardenEquipment"]["Storage"]["Goods"] == [{"Good": "Water", "Amount": 1}]
            and components["Wildfire.BorrowedReturn"] == recovery, "Lost the bucket or return binding")
    print("Original approach retained. At the first impact the next worker targeted", trip["FireCell"])


if __name__ == "__main__":
    if sys.argv[1] == "prepare":
        prepare(*map(Path, sys.argv[2:]))
    else:
        verify(*map(Path, sys.argv[1:]))
