"""Audit the private native saves and one-shot order. Never export a fixture or a log."""
import re
import sys
from pathlib import Path

from crew import check_crew, resume_crew
from pending_wind import reviewed, check_shift
from growth import explain
from gate import check_gate, check_continuation
from runoff import check_runoff, check_rinse
from snapshot import ROOT, Snapshot, require, steady_clock


def compare_replay(control, folder, queued, duration):
    changes = set()
    opening = (0, 1)
    if queued.order.endswith("/smoke"):
        opening = (0, 1, 2)
    elif queued.order.endswith("/5"):
        opening = (0, 1, 2, 5, 6)
    checkpoints = (*opening, 25, 45, 58, 59, 80, duration)
    for step in checkpoints:
        name = {0: "queued", 1: "first", duration: "after"}.get(step, f"step-{step}") + ".timber"
        a = Snapshot(control / name)
        b = Snapshot(folder / name)
        steady_clock(queued, a)
        steady_clock(queued, b)
        require(a.tick == b.tick == queued.tick + step, f"Checkpoint diverged at {step}")
        require((a.native_tick, a.phase) == (b.native_tick, b.phase), f"Clock diverged at {step}")
        require(a.transport == b.transport, f"Transport diverged at {step}")
        # Keep the strict comparison. Diagnose cold native births separately from
        # heat, flame or smoke divergence, even when an earlier checkpoint failed.
        require(len(a.cells) == len(b.cells) == len(queued.cells), "Changed field size")
        changed = set()
        for i, (left, right) in enumerate(zip(a.cells, b.cells)):
            if left == right:
                continue
            require((left | right) & 0xe0f0 == 0, f"Heat or flame diverged at {step} in cell {i}")
            changed.add(i)
        if changed:
            changes.update(changed)
            original, replay, other = explain(queued, a, b, changed)
            print("New plant cells (original, replay)", original, replay, "unexplained", len(other), other[:8])
            plants = sorted(a.plants.items() ^ b.plants.items())
            print("Checkpoint", step, "native plant differences", plants[:12])
    print(f"All {len(checkpoints)} checkpoints match in time, heat, flame and transport")
    require(not changes, f"Cold packed cells differed across replay: {sorted(changes)[:12]}")


def check_flow(folder, log, queued, release, pulse):
    volume = "0.5" if pulse else "3"
    require(release in (4, 5, 25, 100, 160) and queued.root_column == "0", "Expected a dry start")
    require([line for line in log.splitlines() if line.startswith("BURN release=")] ==
            [f"BURN release={release} volume={volume} dx=1"], "Expected one clean release beside the grove")
    levels = {int(step): (float(depth), wet) for step, depth, wet in
              re.findall(r"^BURN pool=(\d+) inlet=\S+ root=(\S+) wet=(True|False)$", log, re.MULTILINE)}
    require(all(levels.get(i) == (0, "False") for i in range(release + 1)), "Water arrived before release")
    depth, wet = levels.get(release + 2, (0, "False"))
    require(depth > 0 and wet == "True", "Flow missed the tree")
    samples = {}
    for delay in (2, 5, 12):
        step = release + delay
        current = Snapshot(folder / f"pool-{step}.timber")
        steady_clock(queued, current)
        column = current.root_column.split(":")
        require(current.tick == queued.tick + step and len(column) >= 4 and
                0 < float(column[0]) < 1 and float(column[3]) == 4, "Expected shallow water at the base")
        samples[delay] = current
    return levels, samples


def check_spark(log, root, queued, ignition, release):
    require(not ignition.order, "Order survived the spark step")
    if release == 4:
        require(queued.order.endswith("/5"), "Expected smoke before the early flood")
        require(not ignition.burning and not ignition.smoke and ignition.cells[root] & 0xc00,
                "Expected a wet base without flame or smoke on the spark step")
        require(not re.search(r"^wildfire_timberborn_player_fire_alert_updated .*?fire_started=[1-9]", log, re.M),
                "Blocked spark raised a fire alert")
        return
    require(ignition.burning == {root}, "Expected one base ignition")
    if queued.order.endswith(("/smoke", "/5")):
        alert = re.search(r"^wildfire_timberborn_player_fire_alert_updated .*?tick=(\d+) fire_started=([1-9]\d*) "
                          r".*?focus_cell_index=(\d+) ", log, re.M)
        require(alert and tuple(map(int, alert.groups())) == (ignition.tick, 1, root),
                "First fire alert should follow the wisp and focus the burning base")


def check_early_flow(log, levels, release, pulse):
    # CellIsUnderwater includes the wave front below FloodContact's first
    # uptake band. A half-unit pulse leaves one extra step of flame.
    lit = {6} if release == 5 else set()
    if pulse:
        front, arrived = levels.get(7, (0, "False"))
        depth, wet = levels.get(8, (0, "False"))
        require(release == 5 and arrived == wet == "True" and 0 < front < .01 - 1e-6 <= depth,
                "Expected a thin film followed by effective contact")
        lit.add(7)
    expected = [f"BURN step={step} base={step in lit} middle=False top=False "
                "keeper=False dead=False active=" for step in range(121)]
    require([line for line in log.splitlines() if line.startswith("BURN step=")] == expected,
            "Unexpected ignition, delayed flare or response")


def check_flood(folder, log, queued, end, grove, release):
    pulse = (folder / "pulse").exists()
    levels, samples = check_flow(folder, log, queued, release, pulse)
    early = release in (4, 5)
    five_steps = queued.order.endswith("/5")
    if early and five_steps:
        check_early_flow(log, levels, release, pulse)
        arrival = samples[2]
        require(not arrival.order and arrival.fuel(ROOT) == queued.fuel(ROOT) and not arrival.ash() and
                not end.ash() and not end.smoke, "Early suppression spent fuel or left smoke or ash")
    for delay, current in samples.items():
        film = early and five_steps and pulse and delay == 2
        if film:
            require(not (current.cells[ROOT] & 0xc00), "The thin film soaked the tree too soon")
        else:
            require(current.cells[ROOT] & 0xc00, "Flood did not wet the selected tree")
        require(all(not (current.cells[i + dz] & 0xc00) for i in grove for dz in (5000, 10000)),
                "Shallow water reached an upper cell")
        if early:
            require(current.burning == ({ROOT} if film else set()), "Wrong flame at early flow checkpoint")
        elif delay == 12:
            require(current.burning and current.burning.isdisjoint(grove), "Expected fire above wet bases")
    # A late flood leaves burning crowns above wet trunks. The young pine has no crown yet.
    late_layers = release == 25 and bool(queued.growth)
    deaths = grove - {21122} if late_layers else set()
    require(not end.burning and end.dead == queued.dead | deaths, "Unexpected final fire or tree deaths")
    for i in grove:
        require(i not in queued.flood_stress, "Expected unstressed pines")
        if not pulse:
            require(0 < end.flood_stress[i] < 1, "Expected native flooding stress")
        expected = queued.fuel(i)
        # Historical orders had time to spend a unit before the early wave arrived.
        if i == ROOT and early and not five_steps:
            expected = (7, 8, 8)
        if late_layers:
            expected = {21022: (6, 0, 0), 21023: (4, 0, 0), 21122: (8, 0, 0), 21123: (6, 0, 0)}[i]
        elif release == 25:
            expected = (4, 0, 0)
        require(queued.trees[i] == end.trees[i] and end.fuel(i) == expected, "Unexpected surviving fuel")
    if pulse:
        middle = Snapshot(folder / "step-80.timber")
        require(middle.flood_stress.get(21023, 0) > 0 and levels[120] == (0, "False") and
                end.root_column == "0" and not any(end.flood_stress.get(i, 0) for i in grove),
                "Expected the smaller pulse to recede and native stress to clear")
    require(not end.water_peak and not end.tainted_ash, "Unexpected contamination")


def check_grove(queued, expected):
    for base in (21022, 21023, 21122, 21123):
        require((base in queued.trees) == (base in expected), "Unexpected grove")
        if base not in expected:
            fuel = (0, 0, 0)
        elif base == 21122 and queued.growth:
            require(0 < queued.growth[base] < 1/3, "Expected one young pine")
            fuel = (8, 0, 0)
        else:
            require(not queued.growth or queued.growth[base] == 1, "Expected a mature pine")
            fuel = (8, 8, 8)
        require(queued.fuel(base) == fuel, "Wrong starting fuel")


def check_late_release(folder, log, profile, queued, end, release):
    require(release == (160 if queued.growth else 100) and
            not (folder / "pulse").exists() and profile in ("", "whole"), "Invalid washout trial")
    settled = Snapshot(folder / "before-flow.timber")
    steady_clock(queued, settled)
    require(settled.tick == queued.tick + release, "Wrong release time")
    _, samples = check_flow(folder, log, queued, release, False)
    check_rinse(log, profile, settled, [*samples.values(), end], release)
    return settled


def audit(folder, control=None):
    mode = (folder / "burn").read_text()
    profile = (folder / "polluted").read_text() if (folder / "polluted").exists() else ""
    root = 20323 if mode == "stand" else ROOT
    log = (folder / "game.log").read_text()
    require(not any(e in log for e in ("Exception:", "Shader error", "BURN failed")), "Run failed")
    if (folder / "crew-step").exists():
        require(mode == "resume" and control, "Missing volunteer trial")
        return resume_crew(folder, control, log)
    if (folder / "continue").exists():
        require(mode == "resume" and control, "Missing continuation control")
        return check_continuation(folder, control, log)
    release = int((folder / "release").read_text()) if (folder / "release").exists() else None
    duration = 180 if release == 160 else 120
    require(f"BURN finished step={duration}" in log, "Incomplete run")
    queued = Snapshot(folder / "queued.timber")
    if (folder / "roll-wind").exists():
        require(mode == "resume" and control, "Expected a cold restart")
        return check_shift(folder, control, queued, Snapshot(folder / "first.timber"),
                           Snapshot(folder / "after.timber"), log)
    require(queued.tick == 1887 and not queued.burning and queued.order, "Wrong pending order")
    reviewed(queued, root)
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
    require(first.tick == queued.tick + 1, "Missed first fire step")
    ignition = first
    if queued.order.endswith(("/smoke", "/5")):
        site, phase = queued.order.rsplit("/", 1)
        steps = 1 if phase == "smoke" else 5
        require(queued.smoke == 0, "Expected a clear grove")
        for age in (1, 2, 5) if steps == 5 else (1,):
            sample = first if age == 1 else Snapshot(folder / f"step-{age}.timber")
            if (folder / "fixed").exists():
                steady_clock(queued, sample)
                require(reviewed(sample, root, remaining=steps - age), f"Missing reviewed wind at step {age}")
            pending = site if age == steps else f"{site}/{steps - age}"
            require(sample.tick == queued.tick + age and sample.order == pending and not sample.burning and
                    sample.trees[root] == queued.trees[root] and sample.fuel(root) == queued.fuel(root) and
                    sample.cells[root] == queued.cells[root], f"Unexpected kindling at step {age}")
            require(sample.smoke == 1 and sample.tainted_smoke == int(bool(profile)),
                    f"Expected one wisp with the pine's contamination at step {age}")
        ignition = Snapshot(folder / f"step-{steps + 1}.timber")
        require(ignition.tick == first.tick + steps and ignition.trees[root] == first.trees[root],
                "Missed spark or changed owner")
    check_spark(log, root, queued, ignition, release)
    require(end.tick == queued.tick + duration and not end.order, "Order survived dispatch")
    require(first.trees[root] == queued.trees[root] == end.trees[root], "Tree identity changed")
    if (folder / "fixed").exists():
        steady_clock(queued, ignition)
        steady_clock(queued, end)
        require(queued.wind == first.wind == ignition.wind == end.wind and end.wind["NextWindChangeTime"] == 7,
                "Expected one steady wind")
        staffed = (folder / "staffed").exists()
        require(queued.bells == first.bells == end.bells == [not staffed], "Incorrect bell staffing")
        if not staffed:
            require(not any(line.split("active=")[1] for line in log.splitlines() if line.startswith("BURN step=")),
                    "Unexpected active trips")
    if mode in ("allow", "corner", "clear", "resume"):
        expected = {21023}
        if mode != "clear":
            expected.add(21122)
        if mode in ("allow", "resume"):
            expected.update((21022, 21123))
        check_grove(queued, expected)
        if mode != "resume":
            border = {"allow": "3 (1 downwind)", "corner": "1 (0 downwind)", "clear": "0 (0 downwind)"}[mode]
            if (folder / "gate").exists():
                border = "4 (2 downwind)"
            require(log.count(f"Adjacent tiles with fuel: {border}") == 2, "Incorrect perimeter")
    if release is not None:
        require((folder / "fixed").exists() and mode in ("allow", "resume") and
                not (folder / "staffed").exists() and not (folder / "gate").exists(), "Invalid flow trial")
    if (folder / "staffed").exists():
        require(mode == "allow" and (folder / "fixed").exists() and not profile, "Invalid staffed setup")
        check_crew(folder, log, expected, queued, end)
    elif (folder / "gate").exists():
        require((folder / "fixed").exists() and mode in ("allow", "resume") and
                (not profile or (folder / "gate").read_text().startswith("air-")) and not (folder / "release").exists(), "Invalid gate trial")
        check_gate(folder, log, expected, queued, end)
    elif release in (4, 5, 25):
        require(not profile, "Invalid suppression trial")
        check_flood(folder, log, queued, end, expected, release)
    elif (folder / "fixed").exists() and mode in ("allow", "corner", "resume"):
        close = mode != "corner"
        require(not end.burning and end.dead - queued.dead == (expected if close else set()),
                "Unexpected fire or dead pines at the end")
        expected_remaining = 0 if close else queued.wood(expected) - 8
        require(end.wood(expected) == expected_remaining, "Unexpected fuel loss")
        if close:
            settled = end if release is None else check_late_release(folder, log, profile, queued, end, release)
            check_runoff(folder, log, profile, queued, ignition, Snapshot(folder / "step-58.timber"), settled)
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
            compare_replay(control, folder, queued, duration)
    print(mode, "burning at end", len(end.burning), "new dead pines", sorted(end.dead - queued.dead),
          "ash in field", queued.ash(), "to", end.ash())
    print("Grove", {i: end.fuel(i) for i in (21022, 21023, 21122, 21123) if i in queued.trees})


if __name__ == "__main__":
    audit(*map(Path, sys.argv[1:]))
