"""Follow the injured Warden across a dawn reload without repeating the effect."""
import json
import re
import sys
import zipfile
from pathlib import Path

import injury
from check import Reading, check_archive, digest, require
from grove import cargo
from ironfire import audit_day


def parent(previous):
    check_archive(previous)
    injury.audit(previous)
    state = Reading(previous / "end.timber", 128)
    require(state.time == 217 * 768 and state.tick == 982, "Expected the first dawn after injury")
    return injury.check_response((previous / "game.log").read_text())[0]["id"]


def prepare(path, previous):
    (path / "follow-warden").write_text(parent(previous))


def check_return(rows, receipts):
    require(rows and rows[0]["equipment"] == "1,0,0" and float(rows[0]["points"]) < 0,
            "Missing loaded patient")
    healed = next((i for i, r in enumerate(rows) if float(r["points"]) == 0), None)
    require(healed is not None, "No recovery")
    require(all(r["equipment"] == "1,0,0" and r["recovery"] == "Idle" for r in rows[:healed]),
            "Started water return before recovery")
    require(all(r["recovery"] == "Idle" or r["critical"] == "False" for r in rows),
            "Tried to return during a critical need")
    require(all(r["phase"] == "Idle" for r in rows), "Unexpected Warden response")
    empty = next((i for i, r in enumerate(rows) if r["equipment"] == "0,0,0"), None)
    require(empty is not None and empty > healed, "No delivery after recovery")
    require(any(r["recovery"] == "Returning" for r in rows[healed:empty]), "No observed return walk")
    require(all(r["equipment"] == "1,0,0" for r in rows[:empty]) and
            all(r["equipment"] == "0,0,0" for r in rows[empty:]), "Unexpected equipment change")
    require(len(receipts) == 1 and receipts[0][0] == rows[0]["id"] and receipts[0][2] == "1",
            "Expected one verified return by the recovered resident")
    print("Healed", rows[healed]["tick"], "returned", rows[empty]["tick"], "to", receipts[0][1])


def check_binding(file, subject, assigned):
    with zipfile.ZipFile(file) as archive:
        entities = json.loads(archive.read("world.json"))["Entities"]
    resident, = [e["Components"] for e in entities if e["Id"] == subject]
    binding = resident["Wildfire.BorrowedReturn"]
    require(binding["Assigned"] == assigned and binding.get("WardenTank", False) == assigned,
            "Wrong return binding or gear")
    if not assigned:
        inventory = resident.get("Inventory:Wildfire.WardenEquipment", {})
        require(not inventory.get("Storage", {}).get("Goods"), "Saved equipment still loaded")
        require(not any(n["Name"] == "Injury" and n["Points"] != 0
                        for n in resident["NeedManager"]["Needs"]), "Saved injury still active")


def audit(path, previous):
    check_archive(path)
    subject = parent(previous)
    require((path / "follow-warden").read_text() == subject and not (path / "injure-warden").exists(),
            "Unexpected follow-up mode")
    source = previous / "end.timber"
    require(digest(source) == digest(path / "copy" / (path.name + ".timber")), "Different input")
    opening = path / "opening.timber"
    require(injury.saved_state(source, subject) == injury.saved_state(opening, subject) and
            cargo(source) == cargo(opening), "Changed injury or cargo at reload")
    log, frames = audit_day(path, source, 217, 3, 982, 982)
    rows = [dict(item.split("=", 1) for item in line.split()[1:])
            for line in log.splitlines() if line.startswith("WARDEN_INJURY ")]
    require(rows and all(r["stage"] == "reload" and r["id"] == subject for r in rows), "Changed subject")
    require([int(r["tick"]) for r in rows] == list(frames), "Missing resident readings")
    receipts = re.findall(r"^wildfire_water_return resident=(\S+) destination=(\S+) units=(\d+) before=\d+ after=\d+$", log, re.M)
    check_return(rows, receipts)
    check_binding(opening, subject, True)
    check_binding(path / "end.timber", subject, False)


if __name__ == "__main__":
    {"prepare": prepare, "audit": audit}[sys.argv[1]](*map(Path, sys.argv[2:]))
