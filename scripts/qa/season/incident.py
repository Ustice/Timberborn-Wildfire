"""Advance just the WF2 fire tick on a disposable copy, then audit the drought."""
import base64
import json
import re
import struct
import sys
from copy import copy
from dataclasses import dataclass
from pathlib import Path
from zipfile import ZipFile

from check import Reading, check_archive, digest, require

DAWN = "dab394e3011eea51ad56a0c8b912615feb7d601d9de9c3883f4ea7308d7512ea"
SEED = 2530023401


@dataclass(frozen=True)
class Case:
    opportunity: int
    roll: int
    cell: int
    template: str

    @property
    def hit(self):
        return self.opportunity * 480

    @property
    def start(self):
        return self.hit - 30

    @property
    def checkpoints(self):
        return [f"fire-{self.hit + age}.timber" for age in (0, 10, 40, 100, 200, 350)] + ["end.timber"]


BIRCH = Case(28, 2, 10337, "Birch")
PINE = Case(34, 3, 11184, "Pine")


def scenario(folder):
    tick = int((folder/"incident").read_text())
    for case in (BIRCH, PINE):
        if tick in (case.start, case.hit):
            return case
    raise ValueError("Unrecognized incident clock")


def advance_tick(data, size, old_tick, seed, new_tick):
    return rewrite_header(data, size, old_tick, seed, tick=new_tick, new_seed=seed)


def rewrite_header(data, size, old_tick, seed, *, tick, new_seed):
    snapshot = json.loads(data)["Singletons"]["WildfireRuntime"]["Snapshot"]
    key, encoded = snapshot.splitlines()[1].split("\t")
    raw = bytearray(base64.b64decode(encoded, validate=True))
    require(key == "OWNED" and struct.unpack_from("<7I", raw) == (4, 1, size, size, 33, old_tick, seed), "Unexpected snapshot")
    require(data.count(encoded.encode()) == 1, "Ambiguous owned payload")
    struct.pack_into("<II", raw, 20, tick, new_seed)
    return data.replace(encoded.encode(), base64.b64encode(raw))


def write_advanced(source, dest, advance):
    with ZipFile(source) as original, ZipFile(dest, "x") as output:
        for item in original.infolist():
            data = original.read(item)
            output.writestr(copy(item), advance(data) if item.filename == "world.json" else data)


def verify_advanced(source, dest, advance):
    with ZipFile(source) as original, ZipFile(dest) as result:
        require(original.namelist() == result.namelist(), "Archive changed")
        for name in original.namelist():
            data = original.read(name)
            require(result.read(name) == (advance(data) if name == "world.json" else data), "Unexpected fixture edit")


def advanced(data, case):
    return advance_tick(data, 50, 37, SEED, case.start)


# Preserve the wind observed at the original pine ignition throughout both
# preparations. All terrain, water, workers and the bell change in game.
def advance_district(data):
    old = b'"WindService":{"WindStrength":0.8767724,"WindDirection":{"X":-0.56505096,"Y":0.55050987},"NextWindChangeTime":80.00842}'
    new = b'"WindService":{"WindStrength":0.283024251,"WindDirection":{"X":0.594446659,"Y":-0.4869234},"NextWindChangeTime":81.25}'
    require(data.count(old) == 1, "Unexpected dawn wind")
    return advanced(data.replace(old, new), PINE)


def prepare_district(source, dest):
    require(digest(source) == DAWN, "Use the pinned private day-80 checkpoint")
    write_advanced(source, dest, advance_district)


def verify_prepared(source, dest):
    require(digest(source) == DAWN, "Wrong district source")
    verify_advanced(source, dest, advance_district)


def prepare(source, dest):
    case = scenario(dest.parent.parent)
    require(digest(source) == DAWN, "Use the pinned private day-80 checkpoint")
    write_advanced(source, dest, lambda data: advanced(data, case))


def verify(source, dest):
    case = scenario(dest.parent.parent)
    if digest(source) == DAWN:
        verify_advanced(source, dest, lambda data: advanced(data, case))
    else:
        require(source.name == f"fire-{case.hit}.timber" and digest(source) == digest(dest), "Unexpected restart")
        state = Reading(source)
        require(state.seed == SEED and state.tick == case.hit and state.cells[case.cell] >> 13, "Expected burning tree")


def wind(file):
    with ZipFile(file) as archive:
        return json.loads(archive.read("world.json"))["Singletons"]["WindService"]


def timeline(observed, case):
    samples = {}
    for row in re.findall(r"^INCIDENT tick=(\d+) flames=(\d+) heat=(\d+) smoke=(\d+) ash=(\d+) first_cell=(-?\d+)", observed, re.M):
        tick, *values = map(int, row)
        require(tick not in samples, "Repeated frame")
        samples[tick] = values
    # The native game can process multiple ticks in one frame. Never fill gaps
    # with invented readings, even if the fire dispatch log itself is complete.
    require(all(t in samples for t in range(case.hit, case.hit + 21)), "Incomplete ignition window")
    return samples


def totals(state):
    burning = [i for i, v in enumerate(state.cells) if v >> 13]
    return [len(burning), max((v >> 4) & 15 for v in state.cells),
            sum((v >> 3) & 7 for v in state.air), sum((v >> 9) & 7 for v in state.air),
            burning[0] if burning else -1]


def trip_timing(folder):
    file = folder/"trip-timing"
    if not file.exists():
        return 1
    require(file.read_text() == "3" and (folder/"district").read_text() in ("protected", "volunteers")
            and scenario(folder) == PINE, "Unexpected pacing trial")
    return 3


def checkpoints(folder):
    case = scenario(folder)
    if trip_timing(folder) == 1:
        return case.checkpoints
    return [*case.checkpoints[:4], "end.timber"]


def audit(folder, *, expected_seed=SEED):
    check_archive(folder)
    case = scenario(folder)
    require((folder/"completed-lock/lock.json").is_file(), "Trial not closed")
    log = (folder/"game.log").read_text()
    require(not re.search(r"SEASON failed|Exception:|Shader error|^wildfire_\w+_failed ", log, re.M), "Native failure")
    observed, marker, _ = log.partition("SEASON finished day=81")
    require(marker and "wildfire_owned_runtime_initialized origin=saved_world " in observed, "Incomplete trial")
    source = Reading(folder/"copy"/(folder.name+".timber"))
    require(source.tick == int((folder/"incident").read_text()) and source.tick in (case.start, case.hit), "Wrong input")
    samples = timeline(observed, case)
    last = source
    timing = trip_timing(folder)
    require(source.seed == expected_seed and (source.tick-case.start)*10000000 + source.phase-8000000 ==
            (source.time - 80*768)*6000000, "Wrong starting phase")
    for name in ["opening.timber", *checkpoints(folder)]:
        file = folder/name
        state = Reading(file)
        require(state.seed == expected_seed and state.tick >= last.tick, "Unexpected tick or seed")
        require((state.tick-source.tick)*10000000 + state.phase-source.phase ==
                (state.time-source.time)*(6000000 // timing),
                "Native and fire clocks disagree")
        if file.stem == "opening":
            require((state.tick, state.time, state.cells, state.air) ==
                    (source.tick, source.time, source.cells, source.air), "Field changed on load")
        if file.stem.startswith("fire-"):
            require(state.tick == int(file.stem[5:]), "Missed incident checkpoint")
            require(samples.get(state.tick) == totals(state), "Live reading and save disagree")
        print(file.stem, state.tick, "field", totals(state), "beavers", state.beavers, "water", state.water)
        last = state
    require(last.time == 81*768, "Not at next dawn")
    ticks = [int(t) for t in re.findall(r"^wildfire_timberborn_runtime_dispatched .*?tick=(\d+) ", observed, re.M)]
    require(ticks == list(range(source.tick+1, last.tick+1)), "Missing or repeated tick")
    rolls = [line for line in observed.splitlines() if line.startswith("wildfire_natural_ignition_")]
    if source.tick == case.start:
        require(len(rolls) == 2 and f"opportunity tick={case.hit} seed={SEED} " in rolls[0] and
                "drought=true " in rolls[0] and
                f"roll={case.roll} chance=4/64 selected={case.cell}" in rolls[0] and
                f"result tick={case.hit} cell={case.cell} kind=DeadVegetation template={case.template} " in rolls[1] and
                "started=true" in rolls[1], "No confirmed ignition")
    else:
        require(not rolls, "Reload repeated ignition")
    print(len(ticks), "steps", len(samples), "frames", *rolls)
    return [samples[t] for t in range(case.hit, case.hit + 21)]


def compare(first, resumed, *, cooling=False):
    case = scenario(first)
    require(case == scenario(resumed) and (not cooling or case == BIRCH), "Incompatible incidents")
    require(digest(first/case.checkpoints[0]) == digest(resumed/"copy"/(resumed.name+".timber")), "Wrong restart source")
    original, replay = audit(first), audit(resumed)
    if cooling:
        # The stronger wind in the original save produces four ash units.
        # Only peak heat changes in the last two measured frames.
        require(original[-2:] == [[0, 1, 0, 4, -1]] * 2, "Expected the buried heat regression")
        original[-2:] = [[0, 0, 0, 4, -1]] * 2
    require(original == replay, "Different incident timeline")
    for name in case.checkpoints:
        a, b = first/name, resumed/name
        left, right = Reading(a), Reading(b)
        materials = sum(x != y for x, y in zip(left.cells, right.cells))
        air = sum(x != y for x, y in zip(left.air, right.air))
        same_wind = wind(a) == wind(b)
        print(name, "different packed cells", materials, "transport", air, "same wind", same_wind)
        # Later native weather draws and settlement activity may diverge.
        expected_changes = 0
        if cooling and left.tick >= case.hit + 40:
            for i in (5336, 5337):
                require((left.cells[i], right.cells[i]) == (4112, 4096), "Unexpected buried rock state")
            expected_changes = 2
        if left.tick <= case.hit + 40:
            require(same_wind and materials == expected_changes and air == 0, "Incident checkpoint diverged")


def cooling(first, resumed):
    compare(first, resumed, cooling=True)


if __name__ == "__main__":
    commands = {"prepare": prepare, "verify": verify, "audit": audit, "compare": compare, "cooling": cooling}
    commands.update({"prepare-district": prepare_district, "verify-prepared": verify_prepared})
    commands[sys.argv[1]](*map(Path, sys.argv[2:]))
