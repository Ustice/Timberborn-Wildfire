"""Check native building identity, gate settings, water and the corresponding fire field."""
import re

from air import SETTINGS as AIR_SETTINGS, check_air, resume_air
from sensor import check_sensor, resume_sensor
from snapshot import ROOT, OUTLET, WALLS, Snapshot, steady_clock


def check_gate(folder, log, grove, queued, end):
    mode = (folder / "gate").read_text()
    initial, pond, tree = queued.gate
    if set(initial) != WALLS | {OUTLET} or initial[OUTLET][1] != 1 or tree or not .89 < pond <= .9:
        raise ValueError("Expected a filled pond, raised gate and dry tree")
    if mode in AIR_SETTINGS:
        return check_air(folder, log, grove, queued, end)
    if mode in ("sensor", "sensor-sill", "unwired"):
        return check_sensor(folder, log, grove, queued, end)
    if mode not in ("closed", "open", "half", "late", "pulse"):
        raise ValueError("Unexpected gate setting")
    rows = re.findall(r"^BURN gate=(\d+) height=(\S+) pond=(\S+) outlet=(\S+) tree=(\S+) wet=(\w+)$", log, re.M)
    if [int(row[0]) for row in rows] != list(range(121)):
        raise ValueError("Incomplete gate trial")
    opening = {"closed": 121, "late": 25}.get(mode, 5)

    def height(step):
        if step < opening or (mode == "pulse" and step >= 6):
            return 1
        return .5 if mode == "half" else 0

    for step, (_, h, _, _, depth, wet) in enumerate(rows):
        if float(h) != height(step) or (step <= opening and (float(depth) > 0 or wet != "False")):
            raise ValueError(f"Wrong gate height or early water at {step}")
    for step in (4, 7, 10, 15, 25, 45, 58, 80, 120):
        name = f"gate-{step}" if step < 25 else f"step-{step}"
        state = Snapshot(folder / (name + ".timber")) if step != 120 else end
        steady_clock(queued, state)
        buildings, storage, depth = state.gate
        if state.tick != queued.tick + step or buildings.keys() != initial.keys() or any(
                value[0] != initial[i][0] for i, value in buildings.items()) or buildings[OUTLET][1] != height(step):
            raise ValueError(f"Unexpected saved waterworks at {step}")
        if step < opening and (storage < .8 or depth or (step == 4 and state.burning != {ROOT})):
            raise ValueError(f"Unexpected flow before opening at {step}")
        if opening == 5 and step == 7 and (storage >= .8 or not 0 < depth < 1 or
                                        not state.cells[ROOT] & 0xc00 or state.burning):
            raise ValueError("No saved suppression at the ignition tile")
    if end.burning or any(queued.trees[i] != end.trees[i] for i in grove):
        raise ValueError("Unexpected final fire or tree identity")
    # A dead stump outside the grove can be replaced by a new sapling.
    # Only compare matching bodies, and still reject every new death outside.
    if any(end.trees.get(i) == queued.trees[i] for i in queued.dead - end.dead):
        raise ValueError("An existing dead pine unexpectedly revived")
    deaths = {i for i in end.dead if i not in queued.dead or end.trees[i] != queued.trees[i]}
    lost = queued.wood(grove) - end.wood(grove)
    if mode == "closed":
        if deaths != grove or lost != queued.wood(grove) or sum(end.fuel(OUTLET)) != 0:
            raise ValueError("Unexpected closed-gate losses")
    elif mode == "late":
        mid = Snapshot(folder / "step-45.timber")
        if (mid.gate[2] <= 0 or not mid.burning or mid.burning.intersection(grove) or
                deaths or any(end.fuel(i) != (4, 0, 0) for i in grove) or
                end.fuel(OUTLET) != (3, 0, 0)):
            raise ValueError("Expected wet bases and fire above the waterline")
    elif deaths or lost != 1 or end.fuel(OUTLET) != (3, 3, 3):
        raise ValueError("Early gate failed to contain fire")
    if (folder / "inspect").exists() and mode == "late":
        for step, text in [(4, "24 / 24 | Fire at the base"), (37, "11 / 24 | Wet base · fire above"),
                           (58, "3 / 9 | Still hot"), (101, "3 / 9 | Wet base · upper fuel gone")]:
            if f"BURN reading={step} on=True text=Fire fuel   {text}" not in log:
                raise ValueError(f"Unexpected native selection at step {step}")
    print(mode, "pond depth", end.gate[1], "tree depth", end.gate[2], "fuel lost", lost)


def check_continuation(folder, control, log):
    scenario = (folder / "gate").read_text()
    if scenario == "air-high":
        return resume_air(folder, control, log)
    if scenario in ("sensor", "sensor-sill"):
        return resume_sensor(folder, control, log)
    source, duration = {"late": ("step-45", 75), "pulse": ("after", 288)}[scenario]
    original = control / (source + ".timber")
    if ((folder / "continue").read_text() != source or
            original.read_bytes() != (folder / "copy" / (folder.name + ".timber")).read_bytes() or
            "BURN review" in log or "BURN gate=" in log or f"BURN finished step={duration}" not in log):
        raise ValueError("Expected untouched post-release checkpoint")
    start = Snapshot(original)
    fresh = Snapshot(folder / "queued.timber")
    if (start.tick != fresh.tick or start.phase != fresh.phase or fresh.native_tick not in (start.native_tick, start.truncated_tick) or
            start.cells != fresh.cells or start.transport != fresh.transport or start.gate != fresh.gate):
        raise ValueError("Fire or hydraulic state changed before unpausing")
    if start.washout != fresh.washout:
        raise ValueError("Washout cursor changed on load")
    if start.native_tick != fresh.native_tick:
        print("Host day clock changed on load", start.native_tick, fresh.native_tick,
              "with identical fire tick and phase", start.tick, start.phase)
    grove = {ROOT - 1, ROOT, ROOT + 99, ROOT + 100}
    levels = []
    for step in sorted(set(range(24, duration, 24)) | {13, 14, 35, duration}):
        name = "after" if step == duration else f"continued-{step}"
        state = Snapshot(folder / (name + ".timber"))
        ticks = state.native_tick - fresh.native_tick
        advance, phase = divmod(start.phase + 6_000_000*ticks, 10_000_000)
        if (advance != step or state.tick != start.tick + advance or state.phase != phase or
                state.gate[0] != start.gate[0] or state.order or state.bells != [True] or
                any(start.trees[i] != state.trees[i] or i in state.dead for i in grove)):
            raise ValueError(f"Clock, gate or tree identity changed at {step}")
        if scenario == "pulse":
            if state.burning or any(start.fuel(i) != state.fuel(i) for i in grove):
                raise ValueError("Drainage changed fuel or ignited the grove")
            levels.append((state.cells[ROOT] >> 10) & 3)
        elif step in (13, 14, 35, 75):
            checkpoint = "after" if step == 75 else f"step-{45+step}"
            other = Snapshot(control / (checkpoint + ".timber"))
            if (state.washout != other.washout or state.transport != other.transport or
                    any((a ^ b) & 0xe0f0 for a, b in zip(state.cells, other.cells))
                    or any(state.fuel(i) != other.fuel(i) for i in grove | {OUTLET})):
                raise ValueError(f"Fire divergence after resuming at {step}")
    if scenario == "pulse":
        if (start.gate[2] <= 0 or state.gate[2] or (start.cells[ROOT] >> 10) & 3 != 3 or
                sorted(set(levels)) != [0, 1, 2] or levels != sorted(levels, reverse=True)):
            raise ValueError(f"Expected drained ground and gradual drying, got {levels}")
        print("Drying after restart", levels)
    else:
        print("Hot restart matched heat, flame, transport and local fuel at 58, 59, 80 and 120")
