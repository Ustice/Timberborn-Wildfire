"""Unattended Waterfalls replay. Count committed fire steps, independent of frames."""
import re
import struct
import sys
from pathlib import Path

from check import Reading, check_archive, digest, observed_steps, require


FOLKTAILS = 736358436
IRON_TEETH = 2212402941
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
                ash=sum(bool(t >> 9 & 7) for t in air))


def check_clock(start, opened, end, observed):
    # The stock day clock lost one native tick on the paused Folktails reload.
    # Require the exact offset for each pinned input. Measure play from opening.
    offset = {FOLKTAILS: -1, IRON_TEETH: 0}
    require(start.seed == opened.seed == end.seed and start.day == 1 and end.time == 2*768, "Wrong colony or dawn")
    require(opened.time-start.time == offset.get(start.seed), "Unexpected native clock on paused reload")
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
    require((folder/"cooling").read_text() == {FOLKTAILS: "ft", IRON_TEETH: "it"}[start.seed], "Wrong faction")
    if start.seed == IRON_TEETH:
        reference = source.with_name("later.timber")
        require(digest(reference) == "3d5b659306eebbb723f4878b0a4b9077a0fe00274d8aaa98232b8a747879fcf0",
                "Expected original manual Iron Teeth continuation")
        later = Reading(reference, 128)
        require(steps[later.tick] == projection(later), "Heat, flames, smoke or ash diverged from manual play")
    history = {start.tick: summarize(projection(start)), **{t: summarize(rows) for t, rows in steps.items()}}
    print("Opening", start.tick, history[start.tick], "dawn", end.tick, history[end.tick])
    for key in history[start.tick]:
        peak = max(history, key=lambda t: history[t][key])
        last = max((t for t in history if history[t][key]), default=None)
        print(key, "peak", history[peak][key], "at", peak, "last", last)
    require(history[start.tick]["fire"] and history[end.tick]["ash"], "Missing ignition or ash")
    require(all(not any(row[k] for k in ("fire", "flash", "heat", "smoke"))
                for tick, row in history.items() if tick > end.tick-60), "Expected 60 clear fire steps before dawn")


if __name__ == "__main__":
    audit(*map(Path, sys.argv[1:]))
