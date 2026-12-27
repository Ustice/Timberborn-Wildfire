"""Remove reserved Thorns on the day 452 builder route, then reload during work."""
import json
from pathlib import Path
import re
import sys
import uuid
from zipfile import ZIP_DEFLATED, ZipFile

from check import check_archive, digest, observed_steps, require
from district import world

MIDGAME = "62abd26a62fb09ebd63fdf2da7682b64e7cd0a05c37f96174afd4f37eedf0c5b"


def prepare(source, dest):
    require(digest(source) == MIDGAME, "Expected the pre-mod midgame copy")
    with ZipFile(source) as original, ZipFile(dest, "x", ZIP_DEFLATED) as output:
        for entry in original.infolist():
            data = original.read(entry)
            if entry.filename == "world.json":
                colony = json.loads(data)
                for x in (62, 65, 71):
                    point = {"X": x, "Y": 68, "Z": 5}
                    bush, = (e for e in colony["Entities"] if
                             e["Components"].get("BlockObject", {}).get("Coordinates") == point)
                    require(bush["Template"] == "BlueberryBush" and data.count(bush["Id"].encode()) == 1,
                            "Expected an unreserved bush by the road")
                    bush.update(Template="Thorns", Id=str(uuid.uuid5(uuid.NAMESPACE_URL, f"wildfire/local/QA-thorn-{x}")),
                                Components={"BlockObject": {"Coordinates": point}})
                data = json.dumps(colony, separators=(",", ":")).encode()
            output.writestr(entry, data, compress_type=ZIP_DEFLATED)


def obstacles(entities):
    return {e["Id"]: e["Components"]["BlockObject"]["Coordinates"]
            for e in entities if e["Template"] == "Thorns"}


def check_worker(entities, worker, target):
    builder, = (e for e in entities if e["Id"] == worker)
    reservation = builder["Components"]["Demolisher"]["ReservedDemolishable"]
    require(reservation == {"Demolishable": target, "ForceDemolish": False}, "Wrong demolition reservation")
    obstacle, = (e for e in entities if e["Id"] == target)
    job = obstacle["Components"]["Demolishable"]
    require(job["IsMarked"] and 0 < job["DemolishTimeLeft"] < 10, "Expected a partially cleared obstacle")


def audit(folder, source):
    check_archive(folder)
    require(digest(source) == digest(folder / "copy" / (folder.name + ".timber")), "Source changed")
    log = (folder / "game.log").read_text()
    require("THORNS cleared" in log and not re.search(
        r"SEASON failed|Exception:|Shader error|^wildfire_\w+_failed ", log, re.M), "Incomplete thorn removal")
    ticks = [tick for _, tick in observed_steps(folder, log)]
    require(ticks and ticks == list(range(ticks[0], ticks[-1] + 1)), "Missing committed step")
    resume = (folder / "thorns").read_text() == "resume"
    jobs = re.findall(r"^THORNS remove=(\w+) worker=(\S+) step=(\d+)", log, re.M)
    require([phase for phase, _, _ in jobs] == (["Working"] if resume else ["Approaching", "Working"]),
            "Wrong removal sequence")
    worker = jobs[-1][1]
    working = world(folder / "working.timber")["Entities"]
    original = world(source)["Entities"]
    before = obstacles(original)
    if not resume:
        outbound, = (key for key, point in before.items() if point == {"X": 62, "Y": 68, "Z": 5})
        del before[outbound]
    require(len(before) == 50 and obstacles(working) == before, "Approach removal changed other obstacles")
    target, = (key for key, point in before.items() if point == {"X": 65, "Y": 68, "Z": 5})
    check_worker(working, worker, target)
    if resume:
        check_worker(original, worker, target)
        require(json.loads((folder / "player-package.json").read_text()) ==
                json.loads((source.parent / "player-package.json").read_text()), "Changed package during reload")
    del before[target]
    cleared = world(folder / "cleared.timber")["Entities"]
    require(obstacles(cleared) == before and target not in json.dumps(cleared), "Removal left a stale reference")
    print("Verified native interruption and surviving obstacles over", len(ticks), "steps")


if __name__ == "__main__":
    if sys.argv[1] == "prepare":
        prepare(*map(Path, sys.argv[2:]))
    else:
        audit(*map(Path, sys.argv[1:]))
