"""Audit an industrial accident and its prevention on a private settlement."""
import re
import sys
from pathlib import Path

from check import Reading, check_archive, digest, observed_steps, require
from cooling import check_elapsed, decode, projection
from incident import advance_tick, verify_advanced, write_advanced
from deck import at, world

OPENING = "a5ace7e2251df8f6dad68bba65e80c13182b63279c897cd66d3453906e15dbc9"
SEED = 2041634612
ROLL = 21600
FLOOR = 48 + 128 * (40 + 128 * 5)


def advance(data):
    return advance_tick(data, 128, 0, SEED, ROLL - 4)


def prepare(source, dest):
    require(digest(source) == OPENING, "Expected the pinned factory opening")
    write_advanced(source, dest, advance)
    verify_advanced(source, dest, advance)


def stock(rows, owner):
    goods = rows[owner]["Components"]["Inventory:Manufactory"]["Storage"]["Goods"]
    return {item["Good"]: item["Amount"] for item in goods}


def flames(field):
    return {i for i, (cell, _) in field.items() if cell >> 13 and cell & 15}


def check_warning(log, cell, working):
    # A second camera binding used to replace the flame warning with the cause
    # without recording a second alert. Later fires can legitimately move focus.
    bindings = re.findall(r"^wildfire_timberborn_player_fire_alert_focus_ready cell_index=(\d+)$", log, re.M)
    sent = [line for line in log.splitlines() if line.startswith("wildfire_timberborn_player_fire_alert_updated ")
            and "notification_sent=true" in line]
    targets = re.findall(r"\bfocus_cell_index=(\d+)\b", "\n".join(sent))
    require(bindings == targets, "Camera bindings differ from the sent warnings")
    origin = [line for line in sent if f"tick={ROLL} " in line]
    advice = "Bakery started a fire." if working else "caught fire. Irrigate"
    require(len(origin) == 1 and f"focus_cell_index={cell} " in origin[0] and advice in origin[0],
            "Expected one named warning at the ignition site")


def check_roll(folder, mode, log, owner, fields):
    review = world(folder/"review.timber")[1]
    goods = stock(review, owner)
    require(goods["WheatFlour"] == 38 and goods["Bread"] == (189 if mode == "full" else 184),
            "Wrong bakery inventory")
    require(review[owner]["Components"].get("PausableBuilding", {}).get("Paused", False) == (mode == "paused"),
            "Wrong bakery pause setting")
    working = mode == "working"
    line, = re.findall(r"^wildfire_natural_ignition_opportunity .*", log, re.M)
    data = dict(re.findall(r"(\w+)=(\S+)", line))
    expected = dict(tick=str(ROLL), seed=str(SEED), drought="false", interval="480",
                    chance="1/64", roll="0", sampled="64", buildings=str(int(working)))
    require(data.items() >= expected.items(), "Unexpected spark roll or workshop count")
    cell = int(data["selected"])
    require((cell == FLOOR) == working and flames(fields[ROLL]) == {cell}, "Wrong ignition site")
    result = "kind=FireUsingBuilding template=Bakery.Folktails" if working else "kind=DeadVegetation"
    require(f"wildfire_natural_ignition_result tick={ROLL} cell={cell} {result}" in log, "Wrong accident type")
    check_warning(log, cell, working)
    after = world(folder/"roll.timber")[1]
    require(owner in after, "Bakery lost on the first spark")
    require(stock(after, owner)["WheatFlour"] == 38 - int(working), "Unexpected flour loss at ignition")
    if working:
        require("source=stored_explosives " not in log.split("SEASON roll day=")[0], "Immediate blast")


def check_response(folder, mode, owner, fields, log, end):
    rows = world(folder/"end.timber")[1]
    if mode in ("full", "paused"):
        require(owner in rows and all(FLOOR not in flames(field) for field in fields.values()), "Idle bakery ignited")
        return
    floor = ((t, field.get(FLOOR, (0,))[0]) for t, field in fields.items())
    first = next((t for t, cell in floor if cell >> 13 and not (cell & 15)), None)
    if mode == "water":
        require(first is None and owner in rows and "source=stored_explosives " not in log,
                "Suppressed bakery burned through")
        require(any(t > ROLL + 5 and field.get(FLOOR, (0,))[0] & 0xc00 for t, field in fields.items()),
                "No wetness reached the burning floor")
        require(not flames(projection(end)) and stock(rows, owner)["WheatFlour"] > 0, "Fire or flour loss continued")
        return
    require(first and first > ROLL + 5 and owner not in rows and "source=stored_explosives " in log,
            "Expected sustained burning, burnout and eventual destruction")
    print("First exhausted flame at the bakery after", first - ROLL, "steps")


def audit(folder, source):
    check_archive(folder)
    log = (folder/"game.log").read_text()
    require(digest(source) == digest(folder/"copy"/(folder.name+".timber")), "Source changed")
    require(not re.search(r"SEASON failed|Exception:|Shader error|^wildfire_\w+_failed ", log, re.M), "Native failure")
    mode = (folder/"bakery").read_text()
    resume = mode in ("water", "dry")
    opening = folder/"opening.timber"
    owner = at(world(source)[1], "Bakery.Folktails", 49, 42, 5)["Id"]
    start, loaded, end = (Reading(file, 128) for file in (source, opening, folder/"end.timber"))
    require(start.tick == loaded.tick == (ROLL if resume else ROLL - 4) and start.seed == loaded.seed == end.seed == SEED
            and loaded.day == 452 and end.tick == ROLL + 32, "Wrong settlement clock")
    require(projection(start) == projection(loaded) and stock(world(source)[1], owner) == stock(world(opening)[1], owner),
            "Load changed the active field or stock")
    observed = observed_steps(folder, log)
    check_elapsed(loaded, end, observed)
    fields = decode((folder/"cooling.bin").read_bytes())
    require(list(fields) == [t for _, t in observed] and fields[end.tick] == projection(end), "Incomplete fire trace")
    if resume:
        require("wildfire_natural_ignition_opportunity" not in log and flames(projection(start)) == {FLOOR} and
                stock(world(source)[1], owner)["WheatFlour"] == 37, "Wrong accident restart")
        before = Reading(folder/"before.timber", 128)
        require(before.tick == ROLL + 5 and flames(projection(before)) == {FLOOR}, "Wrong response time")
    else:
        check_roll(folder, mode, log, owner, fields)
    check_response(folder, mode, owner, fields, log, end)
    print("Bakery", mode, "verified through", end.tick)


if __name__ == "__main__":
    if sys.argv[1] == "prepare":
        prepare(*map(Path, sys.argv[2:]))
    else:
        audit(*map(Path, sys.argv[1:]))
