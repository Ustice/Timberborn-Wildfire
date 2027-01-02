"""Verify suppression at the root independently of the dry crown and later ash washout."""
import re

from runoff import check_rinse
from snapshot import ROOT, Snapshot, require, steady_clock


def check_flow(folder, log, queued, release, pulse):
    volume = "0.5" if pulse else "3"
    require(release in (4, 5, 25, 30, 100, 160) and queued.root_column == "0", "Expected a dry start")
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


def check_early_flow(log, levels, release, pulse):
    # CellIsUnderwater includes the wave front below FloodContact's first
    # uptake band. A half-unit pulse leaves one extra step of flame.
    lit = {6} if release == 5 else set()
    if pulse:
        front, arrived = levels.get(7, (0, "False"))
        depth, wet = levels.get(8, (0, "False"))
        minimum = .01 - 1e-6  # FloodContact.Uptake includes a rounding allowance.
        require(release == 5 and arrived == wet == "True" and 0 < front < minimum <= depth,
                "Expected a thin film followed by effective contact")
        lit.add(7)
    expected = [f"BURN step={step} base={step in lit} middle=False top=False "
                "keeper=False dead=False active=" for step in range(121)]
    require([line for line in log.splitlines() if line.startswith("BURN step=")] == expected,
            "Unexpected ignition, delayed flare or response")


def check_spread(folder, queued, grove, release):
    # Both releases start from the same two burning bases. The middle
    # catches at 28 on the dry path, before the later release.
    before = Snapshot(folder / "step-25.timber")
    steady_clock(queued, before)
    require(before.tick == queued.tick + 25 and before.burning == {ROOT, 21123} and
            before.wood(grove) == 79, "Expected two burning bases before the water arrived")
    if release == 30:
        tail = Snapshot(folder / "step-120.timber")
        steady_clock(queued, tail)
        require(tail.tick == queued.tick + 120 and tail.burning == {26022} and
                tail.cells[21022] & 0xc00 and tail.fuel(21022) == (8, 1, 0),
                "Expected a final burning layer above the wet trunk")


def final_fuel(queued, release, tree):
    if queued.order.endswith("/5"):
        if release == 30:
            return {21022: (8, 0, 0), ROOT: (4, 0, 0), 21122: (7, 0, 0), 21123: (4, 0, 0)}[tree]
        if release == 25 and tree == 21123:
            return (7, 8, 8)
        return queued.fuel(tree)

    # Historical orders already reached the crowns by the step 25 flood.
    if release == 25:
        if not queued.growth:
            return (4, 0, 0)
        return {21022: (6, 0, 0), ROOT: (4, 0, 0), 21122: (8, 0, 0), 21123: (6, 0, 0)}[tree]
    return (7, 8, 8) if tree == ROOT else queued.fuel(tree)


def check_flood(folder, log, queued, end, grove, release):
    pulse = (folder / "pulse").exists()
    levels, samples = check_flow(folder, log, queued, release, pulse)
    early = release in (4, 5)
    five_steps = queued.order.endswith("/5")
    require(release != 30 or five_steps, "Expected five smoke steps before the later flood")
    if five_steps and not early:
        check_spread(folder, queued, grove, release)
    crown_fire = release == 30 or (release == 25 and not five_steps)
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
        if not crown_fire:
            require(current.burning == ({ROOT} if film else set()), "Wrong flame at flow checkpoint")
        elif delay == 12:
            require(current.burning and current.burning.isdisjoint(grove), "Expected fire above wet bases")
    # A late flood leaves burning crowns above wet trunks. The young pine has no crown yet.
    deaths = grove - {21122} if crown_fire and queued.growth else set()
    require(not end.burning and end.dead == queued.dead | deaths, "Unexpected final fire or tree deaths")
    for i in grove:
        require(i not in queued.flood_stress, "Expected unstressed pines")
        if not pulse:
            require(0 < end.flood_stress[i] < 1, "Expected native flooding stress")
        require(queued.trees[i] == end.trees[i] and end.fuel(i) == final_fuel(queued, release, i),
                "Unexpected surviving fuel")
    if pulse:
        middle = Snapshot(folder / "step-80.timber")
        require(middle.flood_stress.get(ROOT, 0) > 0 and levels[120] == (0, "False") and
                end.root_column == "0" and not any(end.flood_stress.get(i, 0) for i in grove),
                "Expected the smaller pulse to recede and native stress to clear")
    require(not end.water_peak and not end.tainted_ash, "Unexpected contamination")


def check_late_release(folder, log, profile, queued, end, release):
    require(release == (160 if queued.growth else 100) and
            not (folder / "pulse").exists() and profile in ("", "whole"), "Invalid washout trial")
    settled = Snapshot(folder / "before-flow.timber")
    steady_clock(queued, settled)
    require(settled.tick == queued.tick + release, "Wrong release time")
    _, samples = check_flow(folder, log, queued, release, False)
    check_rinse(log, profile, settled, [*samples.values(), end], release)
    return settled
