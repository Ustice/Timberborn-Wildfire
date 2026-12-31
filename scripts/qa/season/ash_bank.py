"""Follow two clean piles through a returning badtide, then expose the dry one to smoke."""
from pathlib import Path
import re
import sys

from ash_dawn import singletons
from badtide import BADWATER, wet_cells
from badtide_roots import soil_slot
from check import Reading, check_archive, digest, observed_steps, require
from fire_clock import Clock, check_clock
from player_receipt import check_build

AREA = 128 * 128
BANK = 36 + 128 * 46 + AREA * 5
CHANNEL = 37 + 128 * 46 + AREA * 4
SOURCE = "90fc18aea56135d32f43da79f50af898edfc7862dad9b8185c6b2a6c3d4c776c"


def single_unit(grade):
    return (1 << 9) | (grade << 12)


def check_samples(log):
    samples = [tuple(map(int, row)) for row in re.findall(
        r"^BANK sample=(\d+) bank=(\d+) river=(\d+) removed=(\d+)$", log, re.M)]
    require(len(re.findall(r"^BANK ", log, re.M)) == len(samples) and
            [s for s, *_ in samples] == list(range(2, 135)), "Incomplete bank history")
    for step, bank, river, removed in samples:
        require((river, removed) == ((single_unit(0), 0) if step < 94 else (0, 1)), "Expected one channel washout")
        require(bank == (single_unit(0) if step < 95 else single_unit(1)), "Bank ash must change grade without changing amount")


def check_hints(log):
    clean = "Fertile ash tip=Contaminated soil can spoil this ash. Floods can wash it away."
    dirty = "Contaminated ash tip=Ash can pick up contamination from soil, fuel or toxic smoke."
    events = []
    for line in log.splitlines():
        if line.startswith("HINT "):
            events.append(line)
        elif line.startswith(("SEASON dry ", "SEASON after ", "SEASON fallout ")):
            events.append(line.split()[1])
    prefix = "HINT picked=True enabled=True good="
    require(events == ["dry", prefix + clean, "after", prefix + dirty, "fallout", prefix + dirty],
            "Lost selection, wrong ash name or wrong hover help")


def check_deposits(snapshot, checkpoint, tick):
    # Smoke can leave other piles nearby. The selected unit must keep its original age.
    deposits = []
    for line in snapshot.splitlines():
        if not line.startswith("ASH\t"):
            continue
        cell, quality, units, source, created, updated, _, first_day, last_day = map(int, line.split("\t")[1:])
        if cell in (BANK, CHANNEL):
            require((source, updated, first_day, last_day) == (0, tick, 453, 453),
                    "Wrong loose ash source, observation tick or decay day in ledger")
            deposits.append((cell, quality, units, created))
    expected = {
        "opening": [],
        "dry": [(CHANNEL, 1, 1, 251), (BANK, 1, 1, 251)],
        "after": [(BANK, 3, 1, 251)],
        "fallout": [(BANK, 3, 1, 251)],
    }
    require(sorted(deposits) == expected[checkpoint], "Wrong ash grade, amount or creation tick in ledger")


def check_shore(state, cell_count, flooded):
    tiles = state["TerrainMap"]["Voxels"]["Array"].split()
    soil = state["SoilContaminationSimulator"]["ContaminationLevels"]["Array"].split()
    water = state["WaterMapNew"]["WaterColumns"]["Array"].split()
    wet = wet_cells(water, tiles, cell_count, AREA)
    height, column = divmod(BANK, AREA)
    slot = soil_slot(tiles[column::AREA] + ["0"], height)
    dose = float(soil[slot * AREA + column])
    require(BANK not in wet, "Bank must stay dry")
    if flooded:
        require(dose > 0 and wet.get(CHANNEL) == BADWATER, "Expected polluted ground and a returning badtide")
    else:
        require(dose == 0 and CHANNEL not in wet, "Unexpected contamination or liquid before the badtide")


def check_save(path, step, bank, river):
    reading = Reading(path, 128)
    require(reading.day == 453 and reading.tick == step, "Unexpected fire clock")
    require((reading.air[BANK], reading.air[CHANNEL]) == (bank, river), "Wrong saved ash or remaining smoke")
    state = singletons(path)
    check_deposits(state["WildfireRuntime"]["Snapshot"], path.stem, reading.tick)
    if path.stem == "after":
        require(state["WildfireAshWashout"]["LastCell"] == CHANNEL, "Wrong washout cell")
    check_shore(state, len(reading.cells), path.stem in ("after", "fallout"))
    return Clock(reading.tick, reading.phase, reading.time)


def audit(folder):
    check_archive(folder)
    require(digest(folder / "copy" / (folder.name + ".timber")) == SOURCE, "Wrong day 453 copy")
    log = (folder / "game.log").read_text()
    require("SEASON failed" not in log and "Exception:" not in log, "Native failure")
    check_samples(log)
    check_hints(log)
    check_build(folder, log)
    require((folder / "player-package.json").is_file(), "Missing player package receipt")
    steps = observed_steps(folder, log)
    opening = check_save(folder / "opening.timber", 250, 0, 0)
    dry = check_save(folder / "dry.timber", 254, single_unit(0), single_unit(0))
    after = check_save(folder / "after.timber", 383, single_unit(1), 0)
    fallout = check_save(folder / "fallout.timber", 391, single_unit(5), 0)
    check_clock(opening, [dry, after, fallout], steps)
    print("Channel washed out once, dry bank regraded with the same amount, hover help followed the pile.")


if __name__ == "__main__":
    audit(Path(sys.argv[1]))
