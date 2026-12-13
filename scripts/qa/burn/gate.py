"""Check native building identity, gate settings, water and the corresponding fire field."""
import re

from snapshot import ROOT, OUTLET, WALLS, Snapshot, steady_clock


def check_gate(folder, log, grove, queued, end):
    mode = (folder / "gate").read_text()
    if mode not in ("closed", "open", "half", "late", "pulse"):
        raise ValueError("Unexpected gate setting")
    initial, pond, tree = queued.gate
    if set(initial) != WALLS | {OUTLET} or initial[OUTLET][1] != 1 or tree or not .89 < pond <= .9:
        raise ValueError("Expected a filled pond, raised gate and dry tree")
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
    lost = sum(24-sum(end.fuel(i)) for i in grove)
    if mode == "closed":
        if end.dead - queued.dead != grove or lost != 96 or sum(end.fuel(OUTLET)) != 0:
            raise ValueError("Unexpected closed-gate losses")
    elif mode == "late":
        mid = Snapshot(folder / "step-45.timber")
        if (mid.gate[2] <= 0 or not mid.burning or mid.burning.intersection(grove) or
                end.dead != queued.dead or any(end.fuel(i) != (4, 0, 0) for i in grove) or
                end.fuel(OUTLET) != (3, 0, 0)):
            raise ValueError("Expected wet bases and fire above the waterline")
    elif end.dead != queued.dead or lost != 1 or end.fuel(OUTLET) != (3, 3, 3):
        raise ValueError("Early gate failed to contain fire")
    print(mode, "pond depth", end.gate[1], "tree depth", end.gate[2], "fuel lost", lost)
