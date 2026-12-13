"""Audit the private native saves and one-shot order. Never export a fixture or a log."""
import base64
import json
import re
import struct
import sys
import zipfile
from pathlib import Path

from runoff import check_runoff, western_soil, western_water

COUNT = 165000


def require(ok, reason):
    if not ok:
        raise ValueError(reason)


class Snapshot:
    def __init__(self, file):
        with zipfile.ZipFile(file) as archive:
            data = json.loads(archive.read("world.json"))
        state = data["Singletons"]
        self.wind = state["WindService"]
        clock = state["DayNightCycle"]
        self.native_tick = round(768 * (clock["DayNumber"] + clock["DayProgress"]))
        self.phase = state["WildfireRuntime"].get("FirePhaseTicks")
        self.order = state.get("WildfirePlannedBurn", {}).get("Sites")
        lines = state["WildfireRuntime"]["Snapshot"].splitlines()
        require(lines[0] == "WF\t2" and lines[1].startswith("OWNED\t"), "Expected native material ownership")
        raw = base64.b64decode(lines[1].split("\t")[1], validate=True)
        envelope, version, w, h, d, self.tick, seed = struct.unpack_from("<7I", raw)
        require((envelope, version, w, h, d, seed) == (4, 1, 100, 50, 33, 0), "Unexpected field")
        require(struct.unpack_from("<I", raw, 100)[0] == COUNT and
                struct.unpack_from("<I", raw, 104 + 2 * COUNT)[0] == COUNT, "Invalid field dimensions")
        self.cells = struct.unpack_from(f"<{COUNT}H", raw, 104)
        self.transport = struct.unpack_from(f"<{COUNT}I", raw, 108 + 2 * COUNT)
        self.soil = dict(western_soil(state))
        self.water = dict(western_water(state))
        self.root_column = state["WaterMapNew"]["WaterColumns"]["Array"].split()[1023]
        self.water_peak = max(self.water.values(), default=0)
        self.smoke = sum((v >> 3) & 7 for v in self.transport)
        self.tainted_smoke = sum((v >> 3) & 7 for v in self.transport if v & 0x1c0)
        self.tainted_ash = sum((v >> 9) & 7 for v in self.transport if v & 0x7000)
        self.burning = {i for i, cell in enumerate(self.cells) if cell >> 13}
        self.plants = {}
        self.trees = {}
        self.dead = set()
        self.flood_stress = {}
        self.bells = []
        for e in data["Entities"]:
            if e["Template"] == "Wildfire.FireBell.Folktails":
                self.bells.append(e["Components"].get("PausableBuilding", {}).get("Paused", False))
            if e["Template"] in ("Birch", "Oak", "Pine", "BlueberryBush"):
                point = e["Components"]["BlockObject"]["Coordinates"]
                base = point["X"] + 100 * point["Y"] + 5000 * point["Z"]
                self.plants[base] = e["Template"]
            if e["Template"] != "Pine":
                continue
            parts = e["Components"]
            pos = parts["BlockObject"]["Coordinates"]
            i = pos["X"] + 100 * pos["Y"] + 5000 * pos["Z"]
            flood = parts.get("LivingWaterNaturalResource", {})
            if flood.get("DeathByFlooding"):
                self.flood_stress[i] = flood.get("DyingProgress", 0)
            self.trees[i] = e["Id"].replace("-", "")
            if parts.get("LivingNaturalResource", {}).get("IsDead"):
                self.dead.add(i)

    def fuel(self, base):
        return tuple(self.cells[base + 5000 * height] & 15 for height in range(3))

    def ash(self):
        return sum((v >> 9) & 7 for v in self.transport)


def steady_clock(queued, current):
    # Stock native tick = 0.6 s. This fixture starts without a saved phase
    # and advances two native ticks to prepare its first fire step.
    elapsed = current.native_tick - queued.native_tick
    steps, phase = divmod(2_000_000 + 6_000_000 * elapsed, 10_000_000)
    require(queued.phase == 2_000_000 and current.phase == phase and current.tick == queued.tick + steps,
            "Fire interval drifted against the native day clock")


def compare_replay(control, folder, queued):
    changes = set()
    for step in (0, 1, 25, 45, 58, 59, 80, 120):
        name = {0: "queued", 1: "first", 120: "after"}.get(step, f"step-{step}") + ".timber"
        a = Snapshot(control / name)
        b = Snapshot(folder / name)
        steady_clock(queued, a)
        steady_clock(queued, b)
        require(a.tick == b.tick == queued.tick + step, f"Checkpoint diverged at {step}")
        require((a.native_tick, a.phase) == (b.native_tick, b.phase), f"Clock diverged at {step}")
        require(a.transport == b.transport, f"Transport diverged at {step}")
        # Keep the strict comparison. Diagnose cold native births separately from
        # heat, flame or smoke divergence, even when an earlier checkpoint failed.
        for i, (left, right) in enumerate(zip(a.cells, b.cells)):
            if left == right:
                continue
            require((left | right) & 0xe0f0 == 0, f"Heat or flame diverged at {step} in cell {i}")
            changes.add(i)
        if a.cells != b.cells:
            plants = sorted(a.plants.items() ^ b.plants.items())
            print("Checkpoint", step, "native plant differences", plants[:12])
    print("All eight checkpoints match in time, heat, flame and transport")
    require(not changes, f"Cold packed cells differed across replay: {sorted(changes)[:12]}")


def check_flood(folder, log, queued, end, grove):
    release = int((folder / "release").read_text())
    pulse = (folder / "pulse").exists()
    volume = "0.5" if pulse else "3"
    require(release in (5, 25) and queued.root_column == "0", "Expected a dry start")
    require([line for line in log.splitlines() if line.startswith("BURN release=")] ==
            [f"BURN release={release} volume={volume} dx=1"], "Expected one clean release beside the grove")
    levels = {int(step): (float(depth), wet) for step, depth, wet in
              re.findall(r"^BURN pool=(\d+) inlet=\S+ root=(\S+) wet=(True|False)$", log, re.MULTILINE)}
    require(all(levels.get(i) == (0, "False") for i in range(release + 1)), "Water arrived before release")
    require(levels[release + 2][0] > 0 and levels[release + 2][1] == "True", "Flow missed the tree")
    for delay in (2, 5, 12):
        step = release + delay
        current = Snapshot(folder / f"pool-{step}.timber")
        steady_clock(queued, current)
        column = current.root_column.split(":")
        require(current.tick == queued.tick + step and len(column) >= 4 and
                0 < float(column[0]) < 1 and float(column[3]) == 4, "Expected shallow water at the base")
        require((current.cells[21023] >> 10) & 3, "Flood did not wet the burning tree")
        require(all(not (current.cells[i + dz] & 0xc00) for i in grove for dz in (5000, 10000)),
                "Shallow water reached an upper cell")
        if release == 5:
            require(not current.burning, "Early flow failed to contain the initial flame")
        elif delay == 12:
            require(current.burning and current.burning.isdisjoint(grove), "Expected fire above wet bases")
    require(not end.burning and end.dead == queued.dead, "Unexpected final fire or tree deaths")
    for i in grove:
        require(i not in queued.flood_stress, "Expected unstressed pines")
        if not pulse:
            require(0 < end.flood_stress[i] < 1, "Expected native flooding stress")
        expected = (4, 0, 0) if release == 25 else (7 if i == 21023 else 8, 8, 8)
        require(queued.trees[i] == end.trees[i] and end.fuel(i) == expected, "Unexpected surviving fuel")
    if pulse:
        middle = Snapshot(folder / "step-80.timber")
        require(middle.flood_stress.get(21023, 0) > 0 and levels[120] == (0, "False") and
                end.root_column == "0" and not any(end.flood_stress.get(i, 0) for i in grove),
                "Expected the smaller pulse to recede and native stress to clear")
    require(not end.water_peak and not end.tainted_ash, "Unexpected contamination")


def audit(folder, control=None):
    mode = (folder / "burn").read_text()
    profile = (folder / "polluted").read_text() if (folder / "polluted").exists() else ""
    root = 20323 if mode == "stand" else 21023
    log = (folder / "game.log").read_text()
    require("BURN finished step=120" in log and not any(
        e in log for e in ("Exception:", "Shader error", "BURN failed")), "Incomplete run")
    queued = Snapshot(folder / "queued.timber")
    order = f"{queued.trees[root]}/{root}"
    require(queued.tick == 1887 and not queued.burning and queued.order == order, "Wrong pending order")
    require(queued.fuel(root) == (8, 8, 8), "Unexpected starting pine")
    if mode == "resume":
        require(control and (folder / "copy" / (folder.name + ".timber")).read_bytes() ==
                (control / "queued.timber").read_bytes() and "BURN review" not in log, "Unexpected restart")
    else:
        cancelled = Snapshot(folder / "cancelled.timber")
        require(not cancelled.order and cancelled.cells == queued.cells and cancelled.transport == queued.transport and
                cancelled.tick == queued.tick, "Cancellation or confirmation altered the paused field")
        reviews = [line for line in log.splitlines() if line.startswith("BURN review Ignition points: 1")]
        require(len(reviews) == 2, "Missing both reviews")
        require(all(("Contaminated fuel" in line) == bool(profile) for line in reviews), "Incorrect fuel warning")
    first = Snapshot(folder / "first.timber")
    end = Snapshot(folder / "after.timber")
    require(first.tick == queued.tick + 1 and first.burning == {root} and not first.order,
            "Expected one base ignition")
    require(end.tick == queued.tick + 120 and not end.order, "Order survived dispatch")
    require(first.trees[root] == queued.trees[root] == end.trees[root], "Tree identity changed")
    if (folder / "fixed").exists():
        steady_clock(queued, first)
        steady_clock(queued, end)
        require(queued.wind == first.wind == end.wind and end.wind["NextWindChangeTime"] == 7,
                "Expected one steady wind")
        require(queued.bells == first.bells == end.bells == [True] and
                not any(line.split("active=")[1] for line in log.splitlines() if line.startswith("BURN step=")),
                "Expected a paused bell and no active trips")
    if mode in ("allow", "corner", "clear", "resume"):
        expected = {21023}
        if mode != "clear":
            expected.add(21122)
        if mode in ("allow", "resume"):
            expected.update((21022, 21123))
        for base in (21022, 21023, 21122, 21123):
            require((base in queued.trees) == (base in expected), "Unexpected grove")
            require(queued.fuel(base) == ((8, 8, 8) if base in expected else (0, 0, 0)), "Wrong starting fuel")
        if mode != "resume":
            border = {"allow": "3 (1 downwind)", "corner": "1 (0 downwind)", "clear": "0 (0 downwind)"}[mode]
            require(log.count(f"Adjacent tiles with fuel: {border}") == 2, "Incorrect perimeter")
    if (folder / "release").exists():
        require((folder / "fixed").exists() and mode in ("allow", "resume") and not profile,
                "Invalid release trial")
        check_flood(folder, log, queued, end, expected)
    elif (folder / "fixed").exists() and mode in ("allow", "corner", "resume"):
        close = mode != "corner"
        require(not end.burning and end.dead - queued.dead == (expected if close else set()),
                "Unexpected fire or dead pines at the end")
        require(sum(sum(queued.fuel(i)) - sum(end.fuel(i)) for i in expected) == (96 if close else 8),
                "Unexpected fuel loss")
        if close:
            check_runoff(log, profile, queued, first, Snapshot(folder / "step-58.timber"), end)
        else:
            require(queued.ash() == 0 and end.ash() == 8 and "prepared=0 removed=0 taint_volume=0" in log,
                    "Unexpected diagonal ash or washout")
    if control:
        other = Snapshot(control / "first.timber")
        require(other.cells == first.cells and other.transport == first.transport, "First step diverged")
        finish = Snapshot(control / "after.timber")
        fire_diff = sum(a != b for a, b in zip(finish.cells, end.cells))
        transport_diff = sum(a != b for a, b in zip(finish.transport, end.transport))
        print("Restart differences in fire and transport", fire_diff, transport_diff)
        if (folder / "fixed").exists():
            compare_replay(control, folder, queued)
    print(mode, "burning at end", len(end.burning), "new dead pines", sorted(end.dead - queued.dead),
          "ash in field", queued.ash(), "to", end.ash())
    print("Grove", {i: end.fuel(i) for i in (21022, 21023, 21122, 21123) if i in queued.trees})


if __name__ == "__main__":
    audit(*map(Path, sys.argv[1:]))
