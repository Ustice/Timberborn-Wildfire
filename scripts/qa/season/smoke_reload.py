"""Reload the tainted grove while the same resident is still choking."""
import re
import sys
from pathlib import Path

from breathing import check_worker
from smoke_dose import audit_doses, checkpoint
from check import Reading, check_archive, digest, require
from grove import SITES, cargo, reserve, timing
from ironfire import audit_day
from settled import audit as audit_plan, audit_residents


def parent(previous):
    check_archive(previous)
    source = previous / "fire-607.timber"
    saved = checkpoint(source, 607)
    records = saved.adults
    require((previous / "tainted-oaks").exists() and timing(previous) == 3, "Wrong parent")
    require(list(records.values()) == [(2, 4, 606, 8, 1, 0)], "Expected one choking adult")
    return source, next(iter(records)), saved


def prepare(folder, previous):
    source, actor, _ = parent(previous)
    require(digest(source) == digest(folder / "copy" / (folder.name + ".timber")), "Wrong checkpoint")
    (folder / "watch-smoke-speed").write_text(str(actor))


def audit(folder, previous):
    check_archive(folder)
    source, actor, prior = parent(previous)
    require(digest(source) == digest(folder / "copy" / (folder.name + ".timber")), "Changed copy")
    opening = folder / "opening.timber"
    before, after = Reading(source, 128), Reading(opening, 128)
    require(before.time - after.time in (0, 1), "Native day fraction changed unexpectedly")
    print("Day updates before and after reload", before.time % 768, after.time % 768)
    require((before.tick, before.phase, before.cells, before.air, before.water, before.beavers) ==
            (after.tick, after.phase, after.cells, after.air, after.water, after.beavers), "Changed state on load")
    require(cargo(source) == cargo(opening), "Cargo changed on reload")
    log, frames = audit_day(folder, opening, 216, timing(folder), 607, 607)
    require("GROVE tick=" not in log and "wildfire_natural_ignition_result" not in log, "Repeated ignition")
    closing = Reading(folder / "end.timber", 128).tick
    _, _, saves = audit_doses(folder, log, 607, closing)
    require(saves[607].records == prior.records and saves[607].adults == prior.adults, "Smoke history changed on reload")
    check_worker(log, actor, resumed=True)
    if "wildfire_resident_projection " in log:
        print(audit_plan(log, 607, closing))
        print(audit_residents(log, 607, closing))
    end = folder / "end.timber"
    require(saves[closing].adults.get(actor, ())[3:] == (0, 0, 0), "Dose persisted until dawn")
    require(reserve(end, 5) == 5 and len(cargo(end)) == 1, "Incomplete refill")
    applied = [int(i) for i in re.findall(
        r'^wildfire_warden beaver=\S+ phase=Returning cell=(\d+) status="Water applied"$', log, re.M)]
    require(sorted(applied) == list(SITES) and frames[max(frames)][0] == 0, "Missed or repeated spray")
    print("Five sprays after restart, full reserve, smoke cleared by dawn")


if __name__ == "__main__":
    {"parent": parent, "prepare": prepare, "audit": audit}[sys.argv[1]](*map(Path, sys.argv[2:]))
