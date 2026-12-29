"""Run the first passing drought roll on a copy of the Iron Teeth dawn."""
import re
import sys
from pathlib import Path

from check import Reading, audit_fields, check_archive, digest, observed_steps, require
from incident import advance_tick, verify_advanced, write_advanced, totals

DAWN = "84da560e195ba5ac714e543fb835f8af1461dd6641025d15ba5cdafea6d3a37a"
LATE = "0245d3e8694c3848f9535bf6171f6a330c231bef04f7d39111307a4359479fff"
SEED = 2651073017
HIT = 25 * 480 // 3
START = HIT - 50
OAK = 48 + 128 * 58 + 128 * 128 * 16
PINE = 48 + 128 * 50 + 128 * 128 * 16


def clock(source, folder):
    seal = digest(source)
    require(seal in (DAWN, LATE), "Expected pinned Iron Teeth dawn")
    day, tick = (215, 20) if seal == DAWN else (216, 174)
    timing = folder / "season-clock"
    if timing.exists():
        require(timing.read_text() == "3", "Unsupported season clock")
        rate = 1
    else:
        require(seal == LATE and (folder / "district").read_text() == "station", "Expected station trial")
        rate = 3
    return day, rate, lambda data: advance_tick(data, 128, tick, SEED, START * rate)


def prepare(source, dest):
    _, rate, advance = clock(source, dest.parent.parent)
    write_advanced(source, dest, advance)
    verify_advanced(source, dest, advance)
    (dest.parent.parent / "incident").write_text(str(START * rate))


def audit(folder, source):
    check_archive(folder)
    day, rate, advance = clock(source, folder)
    start, hit = START * rate, HIT * rate
    verify_advanced(source, folder / "copy" / (folder.name + ".timber"), advance)
    observed, frames = audit_day(folder, source, day, rate, start, hit)
    roll = [line for line in observed.splitlines() if line.startswith("wildfire_natural_ignition_")]
    require(roll and f"opportunity tick={hit} seed={SEED}" in roll[0] and
            "drought=true drought_multiplier=4 interval=480 roll=1 chance=4/64 selected=" in roll[0],
            "Expected the first passing drought roll")
    print(*roll, sep="\n")
    require(all(not frames[t][0] for t in frames if t < hit), "Fire before the roll")
    if roll[0].endswith("selected=none"):
        require(len(roll) == 1 and not any(v[0] for v in frames.values()), "Unexpected ignition")
    else:
        cell = int(roll[0].split("selected=")[1])
        allowed = {OAK: "Oak", PINE: "Pine"} if rate == 3 or (folder / "settlement-drying").exists() else {OAK: "Oak"}
        require(cell in allowed and len(roll) == 2 and
                roll[1].endswith(f"result tick={hit} cell={cell} kind=DeadVegetation template={allowed[cell]} started=true"),
                "Unexpected ignition source")
        require(frames[hit][0] == 1 and frames[hit][-1] == cell, "Wrong first flame")
        require({p.stem for p in folder.glob("fire-*.timber")} == {f"fire-{hit+i}" for i in ((0, 10, 40, 100) if rate == 1 else (0, 10, 40, 100, 200))},
                "Missing incident save")
        for t in (hit - 1, hit):
            require(f"OAK tick={t} x=48 y=58 moisture=0 lower=16" in observed, "Root moisture mismatch")
    return frames


def read_restart(folder, source):
    require(digest(source) == digest(folder / "copy" / (folder.name + ".timber")), "Different restart input")
    before, after = Reading(source, 128), Reading(folder / "opening.timber", 128)
    check_restart(before, after)
    return before, after


def check_restart(before, after):
    # DayNightCycle restores fractional progress as an integer update. Only
    # the native clock can reopen one update early. Fire keeps its own phase.
    require((before.day, before.date, before.drought) == (after.day, after.date, after.drought),
            "Calendar or drought changed on reload")
    require(before.time - after.time in (0, 1), "Unexpected native day fraction")
    require((before.tick, before.phase, before.seed) == (after.tick, after.phase, after.seed),
            "Fire clock or seed changed on reload")
    require(before.cells == after.cells and before.air == after.air, "Fire field changed on reload")
    require((before.water, before.stock, before.beavers) == (after.water, after.stock, after.beavers),
            "Water or population changed on reload")


def audit_day(folder, source, day, rate, start, hit):
    log = (folder / "game.log").read_text()
    require(not re.search(r"SEASON failed|Exception:|Shader error|^wildfire_(?!warden_approach_failed cell=)\w+_failed ", log, re.M), "Native failure")
    observed, marker, _ = log.partition(f"SEASON finished day={day + 1}")
    require(marker and "wildfire_owned_runtime_initialized origin=saved_world " in observed, "Incomplete trial")
    require(int((folder / "incident").read_text()) == start,
            "Incorrect timing")
    prior = Reading(source, 128)
    frames = {int(t): list(map(int, values)) for t, *values in re.findall(
        r"^INCIDENT tick=(\d+) flames=(\d+) heat=(\d+) smoke=(\d+) ash=(\d+) first_cell=(-?\d+)", observed, re.M)}
    require(len(frames) == observed.count("INCIDENT tick="), "Repeated or invalid samples")
    dispatches = observed_steps(folder, observed)
    phase = prior.phase // 2_000_000
    updates = (day + 1) * 768 - prior.time
    require(0 < updates <= 768, "Unexpected day")
    end = start + (updates * rate + phase) // 5
    if (folder / "audit-fields").exists():
        print("Verified filtered simulation steps", audit_fields(observed, start, end))
    require(dispatches == [(((t - start)*5 - phase + rate - 1)//rate, t) for t in range(start + 1, end + 1)], "Dispatch gap")
    # Ordinary observations stop before dawn. FinishTrace can flush one
    # more revision after the end checkpoint. Older recordings lack that flush.
    last = start + ((updates - 1) * rate + phase) // 5
    traced = (folder / "fire-cells.bin").is_file()
    if traced and end > last and end in frames:
        require(f"INCIDENT tick={end} " in observed.partition(f"SEASON end day={day + 1} ")[2],
                "Final sample before dawn")
        last = end
    expected = range(start, last + 1)
    missing = [t for t in expected if t not in frames]
    require(list(frames) == sorted(frames) and set(frames).issubset(expected), "Out-of-order frame")
    # Normal speed can dispatch multiple steps in one render frame. Require
    # every dispatch, the ignition window and saved checkpoints. Report gaps.
    require(not missing or rate == 3 and all(t in frames for t in range(hit, hit+21)), "Incomplete observation")
    print(len(dispatches), "dispatches. Missing rendered samples", missing)
    print("Sampled peak", max(v[0] for v in frames.values()), "burning samples", sum(v[0] > 0 for v in frames.values()))
    for name in ["opening", *(p.stem for p in sorted(folder.glob("fire-*.timber"))), "end"]:
        state = Reading(folder / (name + ".timber"), 128)
        require(state.seed == SEED and (state.tick - start) * 10_000_000 + state.phase - prior.phase ==
                (state.time - prior.time) * rate * 2_000_000, "Fire clock mismatch")
        if name == "opening":
            require(state.tick == start and state.time == prior.time and state.cells == prior.cells and
                    state.air == prior.air and state.water == prior.water and state.beavers == prior.beavers,
                    "Dawn changed on reload")
        elif name == "end":
            require(state.time == (day+1)*768 and state.tick == end, "Wrong final dawn")
            if traced and end in frames:
                require(frames[end] == totals(state), "Final trace disagrees with dawn save")
        else:
            expected = totals(state)
            if (folder / "warden-haze").exists():
                # IncidentWatch and the navigator see the same private patch.
                # Its eight observations must never write to the saved field.
                patch, = re.findall(r"^WARDEN_HAZE revision=(\d+) cell=(\d+) ", observed, re.M)
                revision, index = map(int, patch)
                if start + revision < state.tick <= start + revision + 8:
                    require((state.air[index] >> 3) & 7 == 0, "Expected clear saved air under the test patch")
                    expected[2] += 3
            require(state.tick == int(name[5:]) and frames[state.tick] == expected, "Wrong checkpoint")
        print(name, state.tick, totals(state), state.water, state.beavers, "oak fuel", state.cells[OAK] & 15,
              "pine fuel", state.cells[PINE] & 15, "pine wetness", state.cells[PINE] >> 10 & 3)
    return observed, frames


def compare(before, after, source):
    require(digest(source) == LATE, "Compare day 216")
    for item in ("probe/ComputeShaders/wildfire_compute_mac", "copy"):
        def payload(folder):
            return folder / item / (folder.name + ".timber") if item == "copy" else folder / item
        require(digest(payload(before)) == digest(payload(after)), "Different trial input")
    a, b = audit(before, source), audit(after, source)
    require(all(a[tick] == b[tick] for tick in range(START, HIT)), "Different lead-in")
    require(b[HIT][0] == 1 and b[HIT][-1] == OAK, "No oak ignition")
    for label, frames in [("reference", a), ("comparison", b)]:
        print(label, "peak flames", max(v[0] for v in frames.values()), "last flame",
              max((t for t, v in frames.items() if v[0]), default=None),
              "peak smoke", max(v[2] for v in frames.values()), "peak ash", max(v[3] for v in frames.values()))


if __name__ == "__main__":
    {"prepare": prepare, "audit": audit, "compare": compare}[sys.argv[1]](*map(Path, sys.argv[2:]))
