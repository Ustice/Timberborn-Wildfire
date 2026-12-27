"""Unattended Waterfalls replay. Count committed fire steps, independent of frames."""
import json
import re
import struct
import sys
from pathlib import Path

from waterfalls import audit_post, compare_posts
from plant_surfaces import check_surfaces, world as saved_world
from check import Reading, check_archive, digest, observed_steps, require


INPUTS = {row["seed"]: row for row in json.loads(Path(__file__).with_name("cooling-inputs.json").read_text())}
GAME_TICK = 6_000_000
FIRE_STEP = 10_000_000


def active(cell, air):
    return cell & 0xe0f0 or air & 0xe38


def projection(save):
    return {i: pair for i, pair in enumerate(zip(save.cells, save.air)) if active(*pair)}


def decode(data):
    steps = {}
    current = {}
    last = -1
    for tick, index, cell, air in struct.iter_unpack("<IiHI", data):
        if index == -1:
            require(tick not in steps and cell == air == 0, "Invalid cooling header")
            current = steps[tick] = {}
            last = tick
            continue
        require(tick == last and 0 <= index < 128*128*33 and index not in current and active(cell, air),
                "Invalid cooling row")
        current[index] = (cell, air)
    return steps


def summarize(rows):
    cells, air = zip(*rows.values()) if rows else ((), ())
    return dict(fire=sum(bool(c >> 13 and c & 15) for c in cells),
                flash=sum(bool(c >> 13 and not c & 15) for c in cells),
                heat=sum(bool(c & 240) for c in cells),
                peak=max((c >> 4 & 15 for c in cells), default=0),
                smoke=sum(bool(t >> 3 & 7) for t in air),
                ash_tiles=sum(bool(t >> 9 & 7) for t in air),
                ash_units=sum(t >> 9 & 7 for t in air))


def check_clock(start, opened, end, observed):
    require(start.seed in INPUTS and start.seed == opened.seed == end.seed
            and start.day == 1 and end.time == 2*768, "Wrong colony or dawn")
    require(opened.time-start.time == INPUTS[start.seed]["reloadOffset"], "Unexpected native clock on paused reload")
    require((opened.tick, opened.phase) == (start.tick, start.phase), "Reload changed fire time")
    check_elapsed(opened, end, observed)


def check_elapsed(opened, end, observed):
    require((end.tick-opened.tick)*FIRE_STEP + end.phase-opened.phase == (end.time-opened.time)*GAME_TICK,
            "Lost simulation time")
    expected = []
    for tick in range(opened.tick+1, end.tick+1):
        elapsed = (tick-opened.tick)*FIRE_STEP - opened.phase
        expected.append(((elapsed+GAME_TICK-1)//GAME_TICK, tick))
    require(observed == expected, "Fire dispatch shifted relative to game time")


def spread_times(history, observed):
    times = [(0, min(history)), *observed]
    return {count: next((update for update, tick in times if history[tick]["fire"] >= count), None)
            for count in (2, 10, 50)}


def audit(folder, source):
    check_archive(folder)
    require(digest(source) == digest(folder/"copy"/(folder.name+".timber")), "Source changed")
    log = (folder/"game.log").read_text()
    require("SEASON finished day=2" in log and not re.search(
        r"SEASON failed|Exception:|Shader error|^wildfire_\w+_failed ", log, re.M), "Incomplete or failed watch")
    start, opened, end = [Reading(f, 128) for f in (source, folder/"opening.timber", folder/"end.timber")]
    require((start.cells, start.air) == (opened.cells, opened.air), "Paused reload changed field")
    observed = observed_steps(folder, log)
    check_clock(start, opened, end, observed)
    steps = decode((folder/"cooling.bin").read_bytes())
    require(list(steps) == [tick for _, tick in observed], "Missing or reordered fire steps")
    require(steps[end.tick] == projection(end), "Final observation disagrees with save")
    fixture = INPUTS[start.seed]
    require((folder/"cooling").read_text() == fixture["mode"] and digest(source) == fixture["source"],
            "Wrong cooling fixture")
    post = folder/"waterfalls-post"
    require(post.exists() == (folder/"equipped.timber").exists(), "Missing station marker or prepared checkpoint")
    shots = {}
    if post.exists():
        alarm = None
        if (folder/"before-alarm.timber").exists():
            alarm = Reading(folder/"before-alarm.timber", 128)
            require(steps.get(alarm.tick) == projection(alarm), "Alarm field disagrees with save")
        shots = audit_post(folder, log, opened, end, steps, observed, alarm)
    # Adding a building changes the settled field even while paused.
    # Compare those fields to the matching station trial, not a bare map.
    if "manual" in fixture and not post.exists():
        reference = source.with_name("later.timber")
        require(digest(reference) == fixture["manual"], "Expected matching manual continuation")
        later = Reading(reference, 128)
        require(later.seed == opened.seed and steps.get(later.tick) == projection(later),
                "Heat, flames, smoke or ash diverged from manual play")
    history = {start.tick: summarize(projection(start)), **{t: summarize(rows) for t, rows in steps.items()}}
    print("Opening", start.tick, history[start.tick], "dawn", end.tick, history[end.tick])
    print("Game updates from opening to concurrent fueled flames", spread_times(history, observed))
    for key in history[start.tick]:
        peak = max(history, key=lambda t: history[t][key])
        last = max((t for t in history if history[t][key]), default=None)
        print(key, "peak", history[peak][key], "at", peak, "last", last)
    require(history[start.tick]["fire"] and history[end.tick]["ash_tiles"], "Missing ignition or ash")
    require(all(not any(row[k] for k in ("fire", "flash", "heat", "smoke"))
                for tick, row in history.items() if tick > end.tick-60), "Expected 60 clear fire steps before dawn")
    # Earlier captures predate the surface observer. The current unmodified
    # Iron Teeth replay records the slots once, after the last saved step.
    if (folder/"plant-materials.tsv").exists() or "PLANT_SURFACES " in log:
        require(fixture["mode"] == "it-spread" and not post.exists(), "Unexpected pine trial")
        require(check_surfaces(folder, log, saved_world(end.path)) == 0, "Unexpected charred material copies")
    return shots, steps


if __name__ == "__main__":
    if len(sys.argv) == 5 and sys.argv[1] == "--posts":
        paused, staffed, source = map(Path, sys.argv[2:])
        compare_posts(paused, staffed, audit(paused, source), audit(staffed, source))
    else:
        audit(*map(Path, sys.argv[1:]))
