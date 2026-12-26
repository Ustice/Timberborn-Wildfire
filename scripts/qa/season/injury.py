"""Trace one deliberate native Injury and the water owned by that worker."""
import json
import re
import sys
import zipfile
from pathlib import Path

from check import require
from waterfalls import POST, supply


def check_gear(rows):
    # Earlier archives recorded equipment stock but neither ownership nor insulation.
    if not any("owner" in row or "gear" in row for row in rows):
        return
    for row in rows:
        owner = row.get("owner")
        tick = row["tick"]
        require(owner in ("Station", "Borrowed", "Other"), f"Missing native executor at {tick}")
        if row["stage"] == "reload":
            # This worker has a saved Warden tank, never a borrowed brigade bucket.
            returning = row["recovery"] == "Returning"
            require(row["recovery"] in ("Idle", "Returning") and owner == ("Borrowed" if returning else "Other"),
                    f"Wrong tank return owner at {tick}")
            require(not returning or row["equipment"] == "1,0,0", f"Returning an empty tank at {tick}")
            wearing = returning
        else:
            # Employment ends inside the callback. A stale phase can outlive the walk.
            require(row["recovery"] == "Idle" and owner != "Borrowed", f"Premature tank return at {tick}")
            wearing = owner == "Station" and row["phase"] != "Idle"
            require(row["stage"] != "before" or wearing, f"No owned Warden response at {tick}")
        require(row.get("gear") == str(wearing), f"Wrong Warden protection at {tick}")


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
    check_gear(rows)
    return rows


def check_refills(entities, subject, reading):
    # This trial has one station, one Warden job and no foam.
    station, = [e for e in entities if e["Template"] == POST]
    post = station["Id"]
    stock, reserved, _ = map(int, reading.split(","))
    require(supply(station) == stock, "Station water changed at checkpoint")
    expected = {"Inventory": post + ":Wildfire.WardenStation", "GoodAmount": {"Good": "Water", "Amount": 1},
                "FixedAmount": True, "ConsumeGood": False}
    fetching = 0
    for entity in entities:
        parts = entity["Components"]
        job = parts.get("Wildfire.WardenExecutor", {})
        claims = parts.get("GoodReserver", {})
        if job.get("Phase") != 1:
            require(claims.get("StockReservation", {}).get("Inventory") != expected["Inventory"],
                    "Station stock held without a refill")
            continue
        fetching += 1
        require(entity["Id"] != subject and parts.get("Worker", {}).get("Workplace") == post and
                job.get("Station") == post + ":WardenStation" and supply(entity) == 0,
                "Wrong replacement Warden, station or equipment")
        require(claims == {"StockReservation": expected}, "Wrong Warden refill reservation")
    require(fetching == reserved and reserved <= min(stock, 1), "Station and saved Warden reservations disagree")


def check_tank_return(resident, assigned):
    binding = resident.get("Wildfire.BorrowedReturn", {})
    require(binding.get("Assigned") is assigned and binding.get("WardenTank", False) is assigned,
            "Wrong return binding or gear")


def saved_state(path, subject, station=None, *, require_return=False):
    with zipfile.ZipFile(path) as archive:
        entities = json.loads(archive.read("world.json"))["Entities"]
    if station is not None:
        check_refills(entities, subject, station)
    resident, = [e["Components"] for e in entities if e["Id"] == subject]
    if require_return:
        check_tank_return(resident, True)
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
    stations = {int(row["tick"]): row["station"] for row in rows}
    require(all(t in stations for t, _ in saves if t > step), "Missing station observation at checkpoint")
    # The original pre-recovery trial first acquired the return assignment on reload.
    tracks_returns = "recovery" in rows[0]
    points = [(t, saved_state(f, rows[0]["id"], stations[t], require_return=tracks_returns))
              for t, f in saves if t > step]
    require(points and -.25 <= points[0][1] < 0, "Missing saved Injury")
    dawn = saved_state(path / "end.timber", rows[0]["id"], require_return=tracks_returns)
    require(-.25 <= dawn <= 0, "Unexpected dawn Injury")
    print("Interrupted at", step, "first idle", next(r["tick"] for r in rows if r["phase"] == "Idle"),
          "water retained, saved points", points, "dawn", dawn)


if __name__ == "__main__":
    audit(Path(sys.argv[1]))
