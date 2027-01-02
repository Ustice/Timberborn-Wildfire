"""Measure a private, unedited Diorama settlement across the dry day and the following morning."""
import base64
import json
import math
import re
import statistics
import struct
import sys
import zipfile
from collections import Counter
from pathlib import Path

sys.path.append(str(Path(__file__).resolve().parents[1] / "field"))
from body_counts import check_body_counts, serial_rechecks
from player_receipt import check_archive, check_package, digest

SOURCE = "0f8744f0b6de9559a7e5df422975e11f1c6044f4a1d1fdb198e020809dcdc86d"
CELLS = 50 * 50 * 33
# Known pre-mod district identity. Zero is the comparison made before settlement seeding.
ROLLS = {0: 11, 2530023401: 57}


def require(ok, why):
    if not ok:
        raise ValueError(why)


def burning_fuel(cell):
    # A last flash on spent fuel still counts as a flame, but cannot receive water.
    return bool(cell >> 13 and cell & 15)


def owned_field(lines, size):
    require(lines[0] == "WF\t2" and lines[1].startswith("OWNED\t"), "Expected owned material")
    raw = base64.b64decode(lines[1].split("\t")[1], validate=True)
    envelope, version, w, h, d, tick, seed = struct.unpack_from("<7I", raw)
    require((envelope, version, w, h, d) == (4, 1, size, size, 33), "Unexpected field")
    return raw, tick, seed


def is_alive(character):
    require(type(character.get("Alive")) is bool, "Missing resident life state")
    return character["Alive"]


def read_beavers(entities):
    # Timberborn keeps the dead in the registry until removal. Historical
    # exposure probes sampled that whole list, even after the population fell.
    residents = []
    living = Counter()
    for entity in entities:
        template = entity["Template"]
        if template not in ("BeaverAdult", "BeaverChild"):
            continue
        character = entity["Components"].get("Character", {})
        residents.append(character)
        if is_alive(character):
            living[template] += 1
    return (living["BeaverAdult"], living["BeaverChild"]), residents


class Reading:
    def __init__(self, file, size=50):
        self.path = file
        with zipfile.ZipFile(file) as archive:
            world = json.loads(archive.read("world.json"))
        state = world["Singletons"]
        runtime = state["WildfireRuntime"]
        lines = runtime["Snapshot"].splitlines()
        raw, self.tick, self.seed = owned_field(lines, size)
        count = size * size * 33
        require(all(struct.unpack_from("<I", raw, offset)[0] == count for offset in (100, 104 + count*2)),
                "Incorrect number of cells")
        self.cells = struct.unpack_from(f"<{count}H", raw, 104)
        self.air = struct.unpack_from(f"<{count}I", raw, 108 + count*2)
        self.phase = runtime["FirePhaseTicks"]
        clock = state["DayNightCycle"]
        self.day = clock["DayNumber"]
        self.time = self.day * 768 + round(768 * clock["DayProgress"])
        cycle = state["GameCycleService"]
        self.date = (cycle["Cycle"], cycle["CycleDay"])
        entities = world["Entities"]
        self.beavers, self.residents = read_beavers(entities)
        stores = Counter()
        for entity in entities:
            for key, inventory in entity["Components"].items():
                if key.startswith("Inventory:"):
                    for item in inventory.get("Storage", {}).get("Goods", []):
                        if item["Good"] == "Water":
                            stores[entity["Template"].split(".")[0]] += item["Amount"]
        self.drought = state["HazardousWeatherService"]["IsDrought"]
        self.water = sum(stores.values())
        self.stock = (stores["SmallTank"], stores["WaterPump"])
        columns = state["WaterMapNew"]["WaterColumns"]["Array"].split()
        self.wet = sum(float(item.split(":")[0]) > 0 for item in columns)

    def check(self, day):
        require(self.day == day and self.date == {79: (4, 18), 80: (4, 19), 81: (5, 1), 82: (5, 2)}[day],
                "Unexpected cycle or calendar")
        require(self.time == 768*day + (705 if day == 79 else 0), "Missed native day boundary")
        require(0 <= self.phase < 10_000_000 and
                self.tick*10_000_000 + self.phase == (self.time - 61377)*6_000_000, "Clock drift")
        require(not any(v & 0xe0f0 for v in self.cells) and not any(v & 56 for v in self.air),
                "Unexpected heat, flame or smoke on quiet fixture")
        print("day", day, "fire", self.tick, "phase", self.phase, "seed", self.seed,
              "adults/young", self.beavers, "tanks/pump", self.stock, "positive water records", self.wet)


def opportunity(log, seed):
    lines = [line for line in log.splitlines() if line.startswith("wildfire_natural_ignition_")]
    require(len(lines) == 1 and lines[0].startswith("wildfire_natural_ignition_opportunity "), "Expected one roll")
    fields = dict(item.split("=") for item in lines[0].split()[1:])
    require(fields["tick"] == fields["interval"] == "480" and fields["seed"] == str(seed)
            and fields["drought"] == "true" and fields["chance"] == "4/64" and fields["selected"] == "none"
            and int(fields["dead_vegetation"]) > 0 and int(fields["roll"]) == ROLLS.get(seed), "Unexpected drought roll")
    print(lines[0])
    return fields


def summarize_refreshes(owners):
    check_body_counts(owners)
    counts = [int(row["native_refreshed_bodies"]) for row in owners]
    return sum(n > 0 for n in counts), sum(counts), max(counts, default=0)


def summarize_geometry(owners):
    soil, water = "native_soil_geometry_reused", "native_water_geometry_reused"
    if not any(soil in row or water in row for row in owners):
        return None  # Profiles recorded before separate field snapshots.
    for row in owners:
        for key in (soil, water):
            require(row.get(key) in ("True", "False"), f"Missing or invalid {key}")
    return sum(r[soil] == "True" for r in owners), sum(r[water] == "True" for r in owners)


def summarize_paired_plants(owners):
    counts = []
    for row in owners:
        require("native_paired_plants" in row, "Missing plant observation count")
        paired = int(row["native_paired_plants"])
        # Refreshed bodies can have a newly verified plant in the same walk.
        total = int(row["native_bodies_reused"]) + int(row["native_bodies_built"])
        require(0 <= paired <= total, "Invalid plant observation count")
        if paired:
            require(row["native_projection_reused"] == "True", "Plant observations carried into rebuild")
            counts.append(paired)
    return len(counts), sum(counts), max(counts, default=0)


def summarize_prefixes(owners):
    counts = []
    rechecked = any("native_rechecked_bodies" in row for row in owners)
    for row in owners:
        count = int(row["native_checked_prefix"])
        direct = int(row.get("native_rechecked_bodies", "-1")) if rechecked else 0
        require(min(count, direct) >= 0 and count + direct <= int(row["native_bodies_reused"]),
                "Invalid checked body count")
        if count or direct:
            require(row["native_projection_reused"] == "False", "Checked body counted without a rebuild")
        if count:
            counts.append(count)
    return len(counts), sum(counts), max(counts, default=0)


def summarize_rechecks(owners):
    if "native_rechecked_bodies" not in owners[0]:
        return
    counts = [int(row["native_rechecked_bodies"]) for row in owners]
    print("Direct rechecks on", sum(n > 0 for n in counts), "rebuilds,", sum(counts), "bodies")
    serial = serial_rechecks(owners)
    if serial and serial["steps"]:
        print(f"Without binding ranges on {serial['steps']} rebuilds, {serial['bodies']} bodies, "
              f"peak {serial['peakBodies']} at fire tick {serial['peakTick']}")


def summarize_updates(owners):
    # A failed comparison stops native dispatch. Count only completed plans,
    # including local changes on a step that also refreshed its environment.
    reused = [row for row in owners if row["layout_reused"] == "True"]
    patched = [row for row in owners if int(row["refreshed_buildings"]) or
               int(row.get("refreshed_plants", 0)) or int(row.get("refreshed_piles", 0)) or row["refreshed_baseline"] == "True"]
    require(all(row["layout_reused"] == "True" for row in patched), "Patch reported during complete rebuild")
    buildings = sum(int(row["refreshed_buildings"]) for row in patched)
    plants = sum(int(row.get("refreshed_plants", 0)) for row in patched)
    piles = sum(int(row.get("refreshed_piles", 0)) for row in patched)
    water = sum(row["refreshed_baseline"] == "True" for row in patched)
    compared = [row for row in owners if row.get("layout_compared") == "True"]
    require(not compared or compared == reused, "Incomplete independent layout verification")
    print(f"Local changes on {len(patched)} steps, {buildings} building updates, {plants} plant updates, {piles} pile updates, {water} terrain refreshes, "
          f"{len(compared)} layout comparisons")
    for group, label in [(patched, "Local changes"), (reused, "All reused layouts")]:
        if group:
            print(f"{label}, median planning {statistics.median(float(row['plan_ms']) for row in group):.2f} ms")


def summarize_membership(owners, times):
    # Count adjacent pairs only inside the window. Another membership change is a
    # legitimate rebuild, and the last step has no observed successor here.
    following = [(current["layout_change"], ms) for previous, current, ms
                 in zip(owners, owners[1:], times[1:]) if previous["layout_change"] == "Membership"]
    if following:
        causes = Counter(change for change, _ in following)
        print(f"After {len(following)} membership changes, next check {dict(causes)}, "
              f"median {statistics.median(ms for _, ms in following):.2f} ms")


def tick_samples(observed, event, start, end):
    # Pair actual timings by tick. A duplicated record must never conceal a missing one.
    ticks = range(start + 1, end + 1)
    rows = [dict(item.split("=", 1) for item in line.split()[1:])
            for line in observed.splitlines() if line.startswith(event + " ")]
    window = [row for row in rows if int(row["tick"]) in ticks]
    require([int(row["tick"]) for row in window] == list(ticks), f"Incomplete {event} profile")
    return window


def audit_fields(log, opening, end):
    """The CPU replay must match the entire GPU field even on steps with no fire events."""
    tick_samples(log, "wildfire_field_updates_verified", opening - 1, end)
    dispatched = tick_samples(log, "wildfire_timberborn_runtime_dispatched", opening, end)
    # Earlier archives only recorded the decoder. On new trials a replay
    # must also reach publication before the independent GPU comparison.
    publications = tick_samples(log, "wildfire_field_published", opening, end) if "wildfire_field_published " in log else []
    events = {}
    for line in log.splitlines():
        event, _, text = line.partition(" ")
        if event not in ("wildfire_field_updates", "wildfire_field_rest", "wildfire_timberborn_gpu_dispatch_kernel_completed"):
            continue
        row = dict(item.split("=", 1) for item in text.split())
        tick = int(row["tick"])
        if opening < tick <= end:
            key = row.get("kernel", event)
            seen = events.setdefault(tick, {})
            require(key not in seen, f"Duplicate {key} at {tick}")
            seen[key] = row
    patched = 0
    for step in dispatched:
        tick = int(step["tick"])
        observed = events.get(tick, {})
        changes = observed.get("wildfire_field_updates")
        if "wildfire_field_rest" in observed:
            require(len(observed) == 1 and int(step["delta_count"]) == 0, "Rest dispatched a kernel or published deltas")
            continue
        require(changes and changes["patched"] in ("True", "False"), f"Missing changed fields at {tick}")
        require(0 <= int(changes["fire"]) == int(step["delta_count"]) <= int(changes["records"]),
                f"Incorrect number of fire events at {tick}")
        carried = changes["patched"] == "True"
        if carried:
            require("SimulateChangedFields" in observed, "Replay without simulation records")
            if publications:
                require(publications[tick - opening - 1]["full_reads"] == "0",
                        f"Publication re-read the replayed GPU field at {tick}")
            patched += 1
        if "ApplyChangedFields" in observed and "SimulateChangedFields" in observed:
            require(carried, f"Lost ordered input replay at {tick}")
    require(patched, "No filtered fields exercised")
    return patched


def profile(observed, start, end):
    def samples(event):
        return tick_samples(observed, event, start, end)

    times = [float(row["elapsed_ms"]) for row in samples("wildfire_timberborn_dispatch_completed")]
    require(all(math.isfinite(value) and value >= 0 for value in times), "Invalid dispatch duration")
    owners = samples("wildfire_owned_runtime_profile")
    print(f"Dispatch ms, median {statistics.median(times):.2f}, p95 {statistics.quantiles(times, n=20)[18]:.2f}")
    reads = [float(row["capture_ms"]) + float(row["reread_ms"]) for row in owners]
    print(f"Total dispatch time {sum(times)/1000:.2f} s, under 300 ms {sum(ms < 300 for ms in times)} of {len(times)}")
    print(f"Native capture and reread median {statistics.median(reads):.2f} ms")
    changes = samples("wildfire_timberborn_delta_consumer_completed")
    water = [int(row["water_changed"]) for row in changes]
    ignitions = sum(int(row["started_burning"]) for row in changes)
    print(f"Cells started burning {ignitions}, water changes {sum(water)} on {sum(bool(n) for n in water)} steps")
    if "layout_change" in owners[0]:
        causes = Counter(row["layout_change"] for row in owners)
        require(all((row["layout_change"] == "None") == (row["layout_reused"] == "True") for row in owners),
                "Inconsistent reuse diagnostics")
        print("First layout difference", dict(causes))
        summarize_membership(owners, times)
        for cause, count in causes.most_common():
            if cause == "None":
                continue
            plans = [float(row["plan_ms"]) for row in owners if row["layout_change"] == cause]
            print(f"{cause}: {count} rebuilds, {statistics.median(plans):.2f} ms median planning, "
                  f"{sum(plans) / 1000:.2f} s planning across the window")
    if "refreshed_buildings" in owners[0]:
        summarize_updates(owners)
    if "native_projection_reused" in owners[0]:
        reused = [r for r in owners if r["native_projection_reused"] == "True"]
        compared = [r for r in owners if r["native_projection_compared"] == "True"]
        require(not compared or compared == reused, "Incomplete full projection check")
        print("Reused projections", len(reused), "compared to full capture", len(compared))
        if "native_checked_prefix" in owners[0]:
            steps, total, peak = summarize_prefixes(owners)
            print("Partial reads retained on", steps, "rebuilds,", total, "bodies, peak", peak)
            summarize_rechecks(owners)
        geometry = summarize_geometry(owners)
        if geometry is not None:
            print(f"Reused soil coordinates on {geometry[0]}/{len(owners)} steps and water on {geometry[1]}/{len(owners)}")
        if any("native_paired_plants" in row for row in owners):
            steps, total, peak = summarize_paired_plants(owners)
            print("Plant state paired with fuel on", steps, "steps,", total, "observations, peak", peak)
        if any("native_refreshed_bodies" in row for row in owners):
            steps, total, peak = summarize_refreshes(owners)
            print("Native refreshes", steps, "steps,", total, "bodies, peak", peak)
    for value, label in [("True", "Reused"), ("False", "Rebuilt")]:
        group = [ms for ms, row in zip(times, owners) if row["layout_reused"] == value]
        if group:
            print(f"{label} layout on {len(group)} dispatches, median {statistics.median(group):.2f} ms")


def check_player(folder, receipt="player-package.json"):
    return check_package(folder, "SeasonObserver", receipt)


def observed_steps(folder, log):
    messages = [(int(n), int(t)) for n, t in re.findall(
        r"^wildfire_timberborn_runtime_dispatched game_update_id=(\d+) tick=(\d+) ", log, re.M)]
    if not (folder / "player-package.json").exists():
        return messages
    check_player(folder)
    require(not messages, "Player package emitted routine step logs")
    return player_steps(folder)


def read_wind(trace, ticks, held):
    samples = {}
    for line in trace.splitlines():
        tick, x, y, strength = line.split("\t")
        sample = dx, dy, speed = float(x), float(y), float(strength)
        require(sample == (0, 0, 0) or (0 < speed <= 1 and abs(math.hypot(dx, dy) - 1) < 1e-5),
                "Invalid wind")
        require(int(tick) not in samples, "Repeated wind sample")
        samples[int(tick)] = sample
    require(samples and list(samples) == list(ticks), "Wind samples missing or out of order")
    if held:
        require(len(set(samples.values())) == 1, "Wind changed in held trial")
    return samples


def player_steps(folder):
    rows = (folder / "player-dispatch.tsv").read_text().splitlines()
    require(rows and all(re.fullmatch(r"\d+\t\d+", row) for row in rows), "Invalid player clock")
    return [tuple(map(int, row.split("\t"))) for row in rows]


def audit(folder, baseline=None):
    check_archive(folder)
    if baseline:
        check_archive(baseline)
    finish = 81 if baseline else 82
    require((folder / "completed-lock/lock.json").is_file() and (folder / "season").read_text() == str(finish),
            "Expected completed watch")
    source = folder / "copy" / (folder.name + ".timber")
    require(digest(source) == (digest(baseline / "day-80.timber") if baseline else SOURCE), "Unexpected save")
    log = (folder / "game.log").read_text()
    require(not re.search(r"SEASON failed|Exception:|Shader error|^wildfire_\w+_failed ", log, re.M), "Native failure")
    # Unity can finish another tick while quitting. Keep the comparison inside the explicit save window.
    observed, marker, _ = log.partition(f"SEASON finished day={finish}")
    require(marker, "Watch ended early")
    origin = "saved_world" if baseline else "new_world"
    require(f"wildfire_owned_runtime_initialized origin={origin} " in observed, "Unexpected initialization")
    readings = {}
    for day in range(80 if baseline else 79, finish+1):
        tag = "opening" if not readings else "end" if day == finish else f"day-{day}"
        record = readings[day] = Reading(folder / (tag + ".timber"))
        record.check(day)
        require(re.search(fr"^SEASON {tag} day={day} .* hazard={day == 80} ", observed, re.M), "Weather mismatch")
    first = readings[min(readings)]
    require(all(r.seed == first.seed for r in readings.values()), "Fire seed changed")
    require(readings[80].wet > readings[81].wet and readings[80].stock != readings[81].stock, "No drought change")
    steps = [int(t) for t in re.findall(r"^wildfire_timberborn_runtime_dispatched .*?tick=(\d+) ", observed, re.M)]
    require(steps == list(range(first.tick + 1, readings[finish].tick + 1)), "Missing or repeated dispatch")
    profile(observed, readings[80].tick, readings[81].tick)
    roll = opportunity(observed, first.seed)
    if baseline:
        require(roll == audit(baseline), "Drought observation changed after reload")
        for day, tag in [(80, "day-80"), (81, "day-81")]:
            old = Reading(baseline / (tag + ".timber"))
            new = readings[day]
            require(old.seed == new.seed and old.air == new.air, "Air or seed changed")
            changed = sum(a != b for a, b in zip(old.cells, new.cells))
            print("day", day, "different packed cells", changed, "of", CELLS)
            if day == 80:
                require(not changed, "Field changed at load")
    return roll


if __name__ == "__main__":
    args = sys.argv[1:]
    allow_legacy = args[-1:] == ["--allow-legacy"]
    result = audit(*map(Path, args[:-1] if allow_legacy else args))
    if len(args) == 1:
        require(result["seed"] != "0", "Fresh worlds must use a settlement seed")
