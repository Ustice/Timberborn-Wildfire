"""Check the Iron Teeth drought, including pod stock and a path occupied by demolition goods."""
import base64
import json
import re
import struct
import sys
import uuid
import zipfile
from pathlib import Path

from check import Reading, check_archive, digest, profile, require

SOURCE = "6c3532711e89e672a71d2b9bf0bbe1c6916d65d94bb83701bf13c97720bf9bff"


def targets(raw):
    """Decode the WF2 target grid and entity bindings for this quiet settlement."""
    count = 128 * 128 * 33
    pos = 104 + 2 * count

    def read():
        nonlocal pos
        value, = struct.unpack_from("<I", raw, pos)
        pos += 4
        return value

    for section in ("transport", "companion", "target", "slot"):
        require(read() == count, "Incomplete " + section)
        if section == "target":
            grid = pos
        pos += 4 * count
    read()  # last attempt token
    for width in (8, 24):  # known material identities, archived cells
        n = read()
        pos += n * width
    require(read() == 0, "Unexpected pending commands")
    version = read()
    require(version in (1, 2), "Unknown bindings version")
    limit = read()
    entities = {}
    for _ in range(read()):
        identity = uuid.UUID(bytes_le=raw[pos:pos + 16])
        pos += 16
        target = read()
        require(0 < target < limit and target not in entities, "Invalid binding")
        entities[target] = identity
        read()  # next slot
        n = read()
        pos += n * (20 if version == 2 else 16)
    return lambda cell: entities[struct.unpack_from("<I", raw, grid + 4 * cell)[0]]


def stock(entity, key):
    goods = entity["Components"]["Inventory:" + key].get("Storage", {}).get("Goods", [])
    return {item["Good"]: item["Amount"] for item in goods}


def at(entities, index):
    xyz = dict(X=index % 128, Y=index // 128 % 128, Z=index // 16384)
    return {e["Template"]: e for e in entities if e["Components"].get("BlockObject", {}).get("Coordinates") == xyz}


def inspect(file, reading):
    with zipfile.ZipFile(file) as archive:
        world = json.loads(archive.read("world.json"))
    state = world["Singletons"]
    require(state["FactionService"]["Id"] == "IronTeeth", "Wrong faction")
    snapshot = state["WildfireRuntime"]["Snapshot"]
    raw = base64.b64decode(snapshot.splitlines()[1].split("\t")[1], validate=True)
    target = targets(raw)
    entities = world["Entities"]
    by_id = {uuid.UUID(e["Id"]): e for e in entities}
    pods = [e for e in entities if e["Template"] == "BreedingPod.IronTeeth"]
    require(len(pods) == raw.count(struct.pack("<II", 8, 11) + b"BreedingPod") == 3, "Missing native pod declarations")
    pod_state = {}
    for pod in pods:
        pos = pod["Components"]["BlockObject"]["Coordinates"]
        cell = pos["X"] + pos["Y"] * 128 + pos["Z"] * 16384
        require(target(cell) == uuid.UUID(pod["Id"]), "Wrong owner at pod")
        pod_state[pod["Id"]] = (pod["Components"]["BreedingPod"], stock(pod, "BreedingPod"))

    shared = at(entities, 271663)
    surface = shared["Path"]
    pile = shared.get("RecoveredGoodStack")
    goods = stock(pile, "GoodStack") if pile else {}
    fuel = reading.cells[271663] & 15
    require(goods.keys() <= {"Log", "ScrapMetal"}, "Unexpected demolition goods")
    owner = pile if goods.get("Log", 0) else surface
    require(fuel == (2 if owner is pile else 0), "Wrong fuel after hauling")
    require(target(271663) == uuid.UUID(owner["Id"]), "Path and stored goods targets mixed")
    require(by_id[target(287673)]["Template"] == "Overhang2x1.IronTeeth", "Tank took the overhang slot")
    require(by_id[target(270539)]["Template"] == "Platform.IronTeeth", "Pile took the platform slot")
    if reading.day in (214, 215):
        require(goods == {"Log": 3, "ScrapMetal": 20} and fuel == 2, "Unexpected opening stock on path")
        require(all(items == {"Berries": 2, "Water": 2} for _, items in pod_state.values()), "Pod stock changed")
    print(reading.day, "step", reading.tick, "phase", reading.phase, "population", reading.beavers,
          "water", reading.water, "pod cycles and stock", sorted((s["CyclesRemaining"], g) for s, g in pod_state.values()),
          "on path", goods, "fuel", fuel)
    return snapshot, pod_state, surface["Id"], pile and pile["Id"], goods


def audit(folder, parent=None):
    check_archive(folder)
    require((folder / "completed-lock/lock.json").is_file() and (folder / "season").read_text() == "216"
            and (folder / "season-clock").read_text() == "3", "Expected a completed Iron Teeth watch")
    if parent:
        check_archive(parent)
        bundle = "probe/ComputeShaders/wildfire_compute_mac"
        require(digest(folder / bundle) == digest(parent / bundle), "Compute bundle changed")
    original = folder / "copy" / (folder.name + ".timber")
    require(digest(original) == (digest(parent / "day-215.timber") if parent else SOURCE), "Input changed")
    log = (folder / "game.log").read_text()
    failure = re.search(r"SEASON failed|Exception:|Shader error|^wildfire_\w+_failed .*", log, re.M)
    require(not failure, failure.group()[:210] if failure else "")
    observed, marker, _ = log.partition("SEASON finished day=216")
    origin = "saved_world" if parent else "new_world"
    require(marker, "Incomplete trial")
    require(re.search(fr"^wildfire_owned_runtime_initialized origin={origin} .* owners=2382$", observed, re.M),
            "Unexpected opening owner count")
    days = [215, 216] if parent else [214, 215, 216]
    for day in days:
        tag = "opening" if day == days[0] else "end" if day == 216 else "day-215"
        file = folder / (tag + ".timber")
        r = Reading(file, 128)
        require(r.date == (11, day - 196) and r.day == day and r.drought and
                r.time == day * 768 + (666 if day == 214 else 0), "Unexpected calendar or drought")
        require(re.search(fr"^SEASON {tag} day={day} .* hazard=True ", observed, re.M), "Weather mismatch")
        require(r.seed == 2651073017 and 0 <= r.phase < 10_000_000 and
                r.tick * 10_000_000 + r.phase == (r.time - 165018) * 2_000_000, "Wrong seed or fractional clock")
        require(not any(value >> 13 for value in r.cells) and not any(v & 56 for v in r.air), "Unexpected fire or smoke")
        details = inspect(file, r)
        if tag == "opening":
            initial_pods = details[1]
        if day == 216:
            require(details[1].keys() == initial_pods.keys() and all(
                state["CyclesRemaining"] + 1 == initial_pods[key][0]["CyclesRemaining"]
                for key, (state, _) in details[1].items()), "Expected one cycle per native pod")
            require("Log" not in details[-1] and details[-1].get("ScrapMetal", 0) > 0, "No partial haul observed")
        if tag == "opening":
            first = r
            if parent:
                prior = Reading(original, 128)
                require((r.beavers, r.water, r.cells, r.air) == (prior.beavers, prior.water, prior.cells, prior.air),
                        "Reload changed population, stock or fields")
                require(inspect(original, prior) == details, "Reload changed history, pods or recovered stock")
            else:
                require(r.beavers == (17, 4) and r.water == 470, "Wrong colony")
    steps = [(int(update), int(tick)) for update, tick in re.findall(
        r"^wildfire_timberborn_runtime_dispatched game_update_id=(\d+) tick=(\d+) ", observed, re.M)]
    offset = first.time - 165018
    require(steps == [(tick * 5 - offset, tick) for tick in range(first.tick + 1, 175)],
            "Missing, repeated or delayed dispatch")
    profile(observed, first.tick, 174)
    lines = [line for line in observed.splitlines() if line.startswith("wildfire_natural_ignition_")]
    require(len(lines) == 1 and lines[0].startswith("wildfire_natural_ignition_opportunity "), "Expected one opportunity")
    roll = dict(item.split("=", 1) for item in lines[0].split()[1:])
    require(roll["tick"] == "160" and roll["interval"] == "480" and roll["seed"] == str(first.seed) and
            roll["drought"] == "true" and roll["drought_multiplier"] == "4" and roll["chance"] == "4/64" and
            roll["roll"] == "30" and roll["selected"] == "none", "Unexpected drought check")
    print(lines[0])
    if parent:
        other = Reading(parent / "end.timber", 128)
        print("At second dawn changed cells", sum(x != y for x, y in zip(r.cells, other.cells)),
              "transport", sum(x != y for x, y in zip(r.air, other.air)))


if __name__ == "__main__":
    audit(*map(Path, sys.argv[1:]))
