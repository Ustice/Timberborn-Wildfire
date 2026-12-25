"""Trace native factory inventory and atmosphere on a pinned settlement copy."""
import base64
from collections import Counter
import hashlib
import json
from pathlib import Path
import re
import sys
import zipfile

from check import Reading, audit_fields, check_archive, digest, require, tick_samples
from proximity import positions
from settled import audit_residents


def hold_wind(original, dest, *, until="452.75"):
    require(digest(original) == "62abd26a62fb09ebd63fdf2da7682b64e7cd0a05c37f96174afd4f37eedf0c5b",
            "Expected pinned 100-beaver colony")
    with zipfile.ZipFile(original) as source, zipfile.ZipFile(dest, "x", zipfile.ZIP_DEFLATED) as output:
        for entry in source.namelist():
            data = source.read(entry)
            if entry == "world.json":
                key = b'"NextWindChangeTime":452.5132'
                require(data.count(key) == 1, "Unexpected wind forecast")
                data = data.replace(key, f'"NextWindChangeTime":{until}'.encode())
            output.writestr(entry, data)


def read_world(file):
    with zipfile.ZipFile(file) as archive:
        return json.loads(archive.read("world.json"))


def compare(r, wind, original, held):
    saved = Reading(original, 128)
    same_wind = read_world(original)["Singletons"]["WindService"] == wind
    changed = [(i, a ^ b) for i, (a, b) in enumerate(zip(r.cells, saved.cells)) if a != b]
    heat = sum(bool(bits & 0xf0) for _, bits in changed)
    nearby = sum(abs(i % 128 - 34) <= 16 and abs(i // 128 % 128 - 24) <= 16 for i, _ in changed)
    print("compare", r.tick, "native time offset", r.time - saved.time, "same weather", same_wind,
          "changed cells", len(changed), "near factories", nearby, "heat differences", heat)
    require((r.tick, r.phase, r.air) == (saved.tick, saved.phase, saved.air),
            "Fire clock or transported material changed")
    require(r.tick != 3 or not changed, "Restored field differs from save")
    require(not held or same_wind, "Weather changed during held-wind trial")
    require(not any(bits & 0xe000 for _, bits in changed), "Different burning cells")
    # A distant log pickup can change a material cell for a single checkpoint.
    # Always report whole-map differences, even if all fire outcomes match.
    if same_wind:
        require(not heat and not nearby, "Incident diverged under the same wind")


def firework_blasts(log):
    # Fireworks and Explosives share the same heat source tag.
    blasts = re.findall(r"^wildfire_stored_blast tick=(\d+) cell=(\d+) good=(\S+) amount=(\d+)", log, re.M)
    require(blasts and all(60 < int(step) <= 96 and good == "Fireworks" and int(amount) > 0
                           for step, _, good, amount in blasts), "Unexpected secondary inventory effect")
    require(len(blasts) == log.count("source=stored_explosives "), "Mismatched blast receipts")
    return [(int(step), int(amount)) for step, _, _, amount in blasts]


def firework_counts(world):
    counts = Counter()
    for entity in world["Entities"]:
        parts = entity["Components"]
        for name, part in parts.items():
            if name.startswith("Inventory"):
                for item in part.get("Storage", {}).get("Goods", []):
                    if item["Good"] == "Fireworks":
                        counts[entity["Template"]] += item["Amount"]
        # A capacity reservation describes the same goods as the carrier.
        cargo = parts.get("GoodCarrier", {}).get("CarriedGood", {}).get("GoodAmount", {})
        if cargo.get("Good") == "Fireworks":
            counts["carried"] += cargo["Amount"]
    return counts


def verify_fireworks(world, tick, blasts):
    counts = firework_counts(world)
    consumed = sum(amount for step, amount in blasts if step <= tick)
    factories = [e for e in world["Entities"] if e["Template"] == "ExplosivesFactory.Folktails"]
    print("Fireworks", dict(counts), "consumed", consumed)
    require(sum(counts.values()) + consumed == 1250, "Missing or duplicated Fireworks")
    require(counts["LargeWarehouse.Folktails"] == 1200, "Warehouse stock changed")
    if tick <= 60:
        require(len(factories) == 1 and counts["ExplosivesFactory.Folktails"] == 50,
                "Wrong secondary stock before the fire arrived")
    else:
        require(not factories and counts["RecoveredGoodStack"] > 0, "Expected recovered Fireworks")


def contact_steps(log, dry, wet, resume):
    require(dry != wet, "The contact pair must be distinct")
    # Take all records, including unexpected variants such as a geared Warden.
    # Only the order of the two residents within a step is unconstrained.
    rows = (line for line in log.splitlines() if line.startswith(
        ("CONTACT ", "wildfire_flame_contact ", "wildfire_flame_injury ")))
    probes = {}
    for tick in range(4 if resume else 3, 6):
        probe = re.fullmatch(rf"CONTACT tick={tick} cell=(\d+) packed=(\d+)", next(rows, ""))
        require(probe, f"Missing flame probe at {tick}")
        cell, word = map(int, probe.groups())
        require(word <= 0xffff and word >> 13 and word & 15, f"Expected fueled flame at {tick}")
        probes[tick] = cell, word
        expected = [f"wildfire_flame_contact tick={tick} id={wet} wet=True"]
        if tick < 5:
            expected.append(f"wildfire_flame_contact tick={tick} id={dry} wet=False")
        require(sorted(next(rows, "") for _ in expected) == sorted(expected), f"Wrong contacts at {tick}")
        if tick >= 4:
            actor = dry if tick == 4 else wet
            require(next(rows, "") == f"wildfire_flame_injury tick={tick} id={actor} points=-0.25",
                    f"Wrong native Injury at {tick}")
    require(next(rows, None) is None, "Extra flame contact evidence")
    return probes


def audit_contacts(folder, log, resume):
    dry, wet = (folder / "contacts").read_text().splitlines()
    probes = contact_steps(log, dry, wet, resume)

    pending = "3" + "".join(f"/{key.replace('-', '')}/{value}" for key, value in sorted([(dry, 3), (wet, 2)]))
    for tick in ([3, 6, 48] if resume else [0, 3, 6, 48]):
        path = folder / ("opening.timber" if tick == (3 if resume else 0) else f"factory-{tick}.timber")
        world = read_world(path)
        require(world["Singletons"]["WildfireRuntime"].get("FlameContacts") == (pending if tick == 3 else None),
                "Pending contact did not survive exactly one checkpoint")
        actors = {e["Id"]: e["Components"]["NeedManager"]["Needs"] for e in world["Entities"]
                  if e["Id"] in (dry, wet)}

        def points(actor, need):
            return next((n["Points"] for n in actors[actor] if n["Name"] == need), 0)
        if tick == 3:
            require(points(dry, "WetFur") == 0 < points(wet, "WetFur"), "Wrong pair in save")
            if not resume:
                cell, word = probes[tick]
                require(Reading(path, 128).cells[cell] == word, "Probe differs from saved flame")
        for actor in (dry, wet):
            value = points(actor, "Injury")
            require(value == 0 if tick <= 3 else -.25 <= value < 0, "Unexpected saved injury")
    print("Matched three direct contacts. Dry injury at 4, Wet Fur at 5.")


def uninterrupted_peak(folder, log):
    require(not (folder / "opening.timber").exists() and
            {f.name for f in folder.glob("factory-*.timber")} == {"factory-48.timber"},
            "Unexpected save during uninterrupted trial")
    if (folder / "dispatch.tsv").exists():
        rows = (folder / "dispatch.tsv").read_text().splitlines()[1:]
        require([int(row.split()[0]) for row in rows] == list(range(1, 49)), "Missing quiet dispatch")
    else:
        tick_samples(log, "wildfire_timberborn_runtime_dispatched", 0, 48)
    samples = re.findall(r"^FACTORY district tick=(\d+) flames=(\d+) peak=(\d+)$", log, re.M)
    require([int(t) for t, _, _ in samples] == [6, 12] and all(int(n) > 0 for _, n, _ in samples),
            "Missing burning district sample")
    print("Live district (step, flames, peak smoke)", samples)
    return max(int(v) for _, _, v in samples)


def audit(folder, source):
    check_archive(folder)
    require(digest(source) == digest(folder/"copy"/(folder.name+".timber")), "Source changed")
    log = (folder/"game.log").read_text()
    require("FACTORY complete" in log and not re.search(
        r"SEASON failed|Exception:|Shader error|indeterminate operation|^wildfire_\w+_failed ", log, re.M),
        "Incomplete or unsafe watch")
    mode = (folder/"factory").read_text()
    if (folder/"spark-watch").exists():
        require(mode == "hold" and "SPARK complete" in log and "SPARK floor " in log and
                (folder/"spark-mixed.png").is_file(), "Missing partly wet lodge inspection")
    resume = mode.endswith("resume")
    follow = mode == "follow"
    blasts = firework_blasts(log) if follow else []
    opening = 48 if follow else 3 if resume else 0
    peak = 0
    ticks = (48, 54, 60, 72, 96) if follow else (0, 1, 3, 6, 12, 24, 48)
    if mode == "hold-live":
        ticks = (48,)
        peak = uninterrupted_peak(folder, log)
    if (folder/"audit-fields").exists():
        print("Verified filtered simulation steps", audit_fields(log, opening, ticks[-1]))
    require("Resident population differs" not in log, "Resident selection mismatch")
    population = {}
    if "living_only=true" in log:
        samples = tick_samples(log, "wildfire_timberborn_beaver_field_exposure_sampled", opening, ticks[-1])
        require(all(row.get("living_only") == "true" and row["available"] == "true" for row in samples),
                "Missing living population reading")
        population = {int(row["tick"]): row for row in samples}
        if "wildfire_settled_plan_verified" in log:
            audit_residents(log, opening, ticks[-1])
    for tick in (t for t in ticks if t >= opening):
        file = folder/("opening.timber" if tick == opening else f"factory-{tick}.timber")
        r = Reading(file, 128)
        require(r.tick == tick, "Missed checkpoint")
        if tick in population:
            row = population[tick]
            require(len(list(positions(r.residents, row))) == int(row["sampled_beavers"]),
                    f"Living population disagrees with the save at {tick}")
        world = read_world(file)
        wind = world["Singletons"]["WindService"]
        held = mode.startswith("hold")
        if held:
            require(wind["NextWindChangeTime"] == 452.75, "Expected the delayed forecast")
        if follow and tick == opening:
            previous = Reading(source, 128)
            require((r.tick, r.phase, r.cells, r.air) == (previous.tick, previous.phase, previous.cells, previous.air),
                    "A running incident changed on reload")
        if resume:
            compare(r, wind, source.parent/f"factory-{tick}.timber", held)
        goods = [item["Amount"] for e in world["Entities"] if e["Template"] == "ExplosivesFactory.Folktails"
                 for item in e["Components"]["Inventory:Manufactory"]["Storage"]["Goods"] if item["Good"] == "Explosives"]
        burning = sum(bool(v & 0xe000) for v in r.cells)
        smoke = max(v >> 3 & 7 for v in r.air)
        peak = max(peak, smoke)
        print(tick, goods, "burning", burning, "peak smoke", smoke)
        if not tick:
            require(goods == [5, 5] and not burning and not smoke, "Wrong factory baseline")
        if follow:
            require(not goods, "Factory stock returned")
            if tick == opening:
                require(burning and smoke, "Expected an active incident at the follow-up checkpoint")
            verify_fireworks(world, tick, blasts)
            if tick == 96:
                print("Fire still active" if burning or smoke else "Fire cleared")
        elif tick == 48:
            require(not goods and not burning and not smoke, "Factories or field still active")
    if follow:
        print("Confirmed secondary fire in Fireworks", len(blasts), "events,", sum(n for _, n in blasts), "goods")
        return
    if (folder / "contacts").exists():
        audit_contacts(folder, log, resume)
    require(peak >= 6, "No dense plume observed")
    registrations = log.count("source=stored_explosives ")
    if resume:
        baseline = (source.parent/"game.log").read_text()
        registrations += baseline.split("SEASON factory-3 ", 1)[0].count("source=stored_explosives ")
    require(registrations == 10, "Missing or replayed inventory effect")
    print("Verified ten inventory effects", "across reload" if resume else "without reload")


def clock_sample(r, period):
    elapsed = r.time - (452 * 768 + 351)
    interval = period * 2_000_000
    require(0 <= r.phase < interval and r.tick * interval + r.phase == elapsed * 6_000_000,
            "Native clock and saved fire phase disagree")
    return elapsed


def compare_fire(before, after):
    """Compare two audited runs on the same clock, including every charged damage identity."""
    for folder in (before, after):
        require((folder/"factory").read_text() in ("hold", "hold-live"), "Expected a fresh held-wind trial")
        source = folder/"copy"/(folder.name+".timber")
        # The private fixture ZIP timestamps vary. Pin the actual input world.
        with zipfile.ZipFile(source) as archive:
            checksum = hashlib.sha256(archive.read("world.json")).hexdigest()
        require(checksum == "67a0958ba3366b95908533844f4d8f43a38c69cea7b502dbda5111c147f01aba",
                "Unexpected held-wind world")
        audit(folder, source)

    def damage(runtime):
        # Timberborn generates new entity IDs for seedlings and dropped goods.
        # Only zero-loss, never-hit records can be compared by family alone.
        records = Counter()
        for line in runtime["Snapshot"].splitlines():
            if line.startswith("BURN\t"):
                _, encoded, amount, tick = line.split("\t")
                key = base64.b64decode(encoded, validate=True).decode()
                if amount == tick == "0":
                    key = key.split(":", 1)[0]
                records[key, amount, tick] += 1
        require(records, "Missing owner records")
        return records

    continuous = any((folder/"factory").read_text() == "hold-live" for folder in (before, after))
    for tick in ((48,) if continuous else (0, 1, 3, 6, 12, 24, 48)):
        name = f"factory-{tick}.timber" if tick else "opening.timber"
        a, b = Reading(before/name, 128), Reading(after/name, 128)
        require(a.tick == b.tick == tick and a.seed == b.seed and clock_sample(a, 5) == clock_sample(b, 5),
                "Clock or seed changed")
        x, y = (read_world(r.path)["Singletons"] for r in (a, b))
        require(x["WindService"] == y["WindService"], "Wind changed")
        require(a.cells == b.cells and a.air == b.air, f"Fire or atmosphere differed at {tick}")
        require(damage(x["WildfireRuntime"]) == damage(y["WildfireRuntime"]), f"Damage differed at {tick}")
        print("Matched fire, atmosphere and damage at", tick)


def cadence(normal, paired):
    """Compare equal fire steps. Native work can diverge under the slower clock."""
    for folder, period in ((normal, 5), (paired, 6)):
        check_archive(folder)
        require((folder / "factory").read_text() == "hold", "Expected a held-wind start")
        log = (folder / "game.log").read_text()
        require("FACTORY complete" in log and log.count("source=stored_explosives ") == 10,
                "Incomplete fire trial")
        steps = re.findall(r"^wildfire_timberborn_runtime_dispatched game_update_id=(\d+) tick=(\d+) ", log, re.M)
        require(steps == [(str((t * period + 2) // 3), str(t)) for t in range(1, 49)], "Unexpected fire schedule")
        require(log.count("native_full_audit=True") == 48 and log.count("fuel_ready=") == 48,
                "Missing independent checks or sliced preparation")

    for tick in (0, 1, 3, 6, 12, 24, 48):
        name = f"factory-{tick}.timber" if tick else "opening.timber"
        a, b = Reading(normal / name, 128), Reading(paired / name, 128)
        require(a.tick == b.tick == tick and a.seed == b.seed, "Unexpected step or seed")
        require(read_world(a.path)["Singletons"]["WindService"] == read_world(b.path)["Singletons"]["WindService"],
                "Changing wind confounds the two schedules")
        changed = sum(bool((x ^ y) & 0xe0f0) for x, y in zip(a.cells, b.cells, strict=True))
        if tick == 0:
            require(a.cells == b.cells and a.air == b.air, "Opening fields differ")
        print("step", tick, "native ticks", clock_sample(a, 5), clock_sample(b, 6),
              "heat or burning differences", changed, "air differences", sum(x != y for x, y in zip(a.air, b.air, strict=True)))


if __name__ == "__main__":
    if sys.argv[1] == "compare-fire":
        compare_fire(*map(Path, sys.argv[2:]))
    elif sys.argv[1] == "cadence":
        cadence(*map(Path, sys.argv[2:]))
    elif sys.argv[1] == "hold-day":
        hold_wind(*map(Path, sys.argv[2:]), until="453.25")
    elif sys.argv[1] == "hold":
        hold_wind(*map(Path, sys.argv[2:]))
    else:
        audit(*map(Path, sys.argv[1:]))
