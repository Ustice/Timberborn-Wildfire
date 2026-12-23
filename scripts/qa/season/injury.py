"""Trace one deliberate native Injury and the water owned by that worker."""
import json
import re
import sys
import zipfile
from pathlib import Path

from check import require


def check_response(log, phase="Approaching"):
    rows = [dict(item.split("=", 1) for item in line.split()[1:])
            for line in log.splitlines() if line.startswith("WARDEN_INJURY ")]
    require(len(rows) >= 4, "Missing injury or follow-up")
    before, after, *following = rows
    require(before["stage"] == "before" and after["stage"] == "after" and
            all(r["stage"] == "follow" for r in following), "Expected exactly one injection")
    require(len({r["id"] for r in rows}) == 1, "Changed resident")
    ticks = [int(r["tick"]) for r in rows[1:]]
    require(before["tick"] == after["tick"] and ticks == sorted(set(ticks)), "Invalid observation order")
    require(before["phase"] == phase and before["assigned"] == "True" and
            before["critical"] == "False" and float(before["points"]) == 0, "Unexpected initial state")
    require(after["critical"] == "True" and float(after["points"]) == -.25, "Need effect missing")
    require(after["employed"] == "False", "Critical injury did not end employment")
    require(all(r["assigned"] == "False" for r in rows[1:]), "Injured worker still assigned to the station")
    require(before["station"] == after["station"], "Station stock or reservations changed during injection")
    require(all(r["equipment"] == "1,0,0" for r in rows), "Water lost or equipment reserved")
    require(all(float(r["points"]) >= -.25 for r in following), "Additional injury")
    require(not any(r["phase"] in ("Applying", "AwaitingApplication") for r in following),
            "Injured Warden continued applying water")
    require(any(r["phase"] == "Idle" for r in following), "Response never released")
    return rows


def saved_state(path, subject):
    with zipfile.ZipFile(path) as archive:
        entities = json.loads(archive.read("world.json"))["Entities"]
    resident, = [e["Components"] for e in entities if e["Id"] == subject]
    points = next((n["Points"] for n in resident["NeedManager"]["Needs"] if n["Name"] == "Injury"), 0)
    stock = resident.get("Inventory:Wildfire.WardenEquipment", {}).get("Storage", {}).get("Goods", [])
    require(stock == [{"Good": "Water", "Amount": 1}], "Saved equipment water changed")
    return points


def audit(path):
    phase = (path / "injure-warden").read_text().capitalize()
    require(phase in ("Approaching", "Applying"), "Wrong trial mode")
    log = (path / "game.log").read_text()
    rows = check_response(log, phase)
    responders = re.findall(r'^wildfire_warden beaver=(\S+) phase=Returning cell=\d+ status="Water applied"$',
                            log, re.M)
    require(responders and rows[0]["id"] not in responders, "No replacement or injured Warden sprayed")
    require((path / "injury.png").is_file(), "Missing native alert capture")
    step = int(rows[0]["tick"])
    saves = sorted((int(f.stem.split("-")[1]), f) for f in path.glob("fire-*.timber"))
    points = [(t, saved_state(f, rows[0]["id"])) for t, f in saves if t > step]
    require(points and -.25 <= points[0][1] < 0, "Missing saved Injury")
    dawn = saved_state(path / "end.timber", rows[0]["id"])
    require(-.25 <= dawn <= 0, "Unexpected dawn Injury")
    print("Interrupted at", step, "first idle", next(r["tick"] for r in rows if r["phase"] == "Idle"),
          "water retained, saved points", points, "dawn", dawn)


if __name__ == "__main__":
    audit(Path(sys.argv[1]))
