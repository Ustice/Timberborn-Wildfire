"""Audit field and sensor data after native dynamite, including a restart during smoke."""
import json
from pathlib import Path
import re
import sys
import zipfile

from check import Reading, check_archive, digest, require, SOURCE


def sample(file):
    field = Reading(file)
    with zipfile.ZipFile(file) as archive:
        world = json.loads(archive.read("world.json"))
    entities = world["Entities"]
    charges = sum(e["Template"] == "Dynamite.Folktails" for e in entities)
    readings = [e["Components"]["Wildfire.AirQualitySensor"] for e in entities
                if e["Template"] == "Wildfire.AirQualitySensor.Folktails"]
    smoke = {i: (v >> 3) & 7 for i, v in enumerate(field.air) if v & 56}
    require(len(readings) == int(field.tick != 0), "Missing or duplicate air sensor")
    signal = readings[0]["Smoke"] if readings else 0
    print(file.stem, "step", field.tick, "charges", charges, "smoke", smoke, "sensor", signal)
    require(not any(v & 0xe0f0 for v in field.cells), "Heat or fire during demolition")
    require(not any(v & 0x7fc0 for v in field.air), "Pollution or ash during demolition")
    require(all(v <= 3 for v in smoke.values()), "Dense smoke during demolition")
    require(all(s["Contamination"] == 0 and s["Metric"] == "Smoke" for s in readings),
            "Unexpected instrument state")
    return field, charges, smoke, signal


def audit(folder, previous=None):
    check_archive(folder)
    if previous:
        check_archive(previous)
    resume = (folder/"demolition").read_text() == "resume"
    require(resume == bool(previous), "Unexpected demolition mode")
    source = folder/"copy"/(folder.name + ".timber")
    require(digest(source) == (digest(previous/"smoke.timber") if resume else SOURCE), "Unexpected source")
    opening, remaining, cloud, signal = sample(folder/"opening.timber")
    require(remaining == int(resume) and bool(cloud) == resume, "Wrong opening conditions")
    log = (folder/"game.log").read_text()
    require("DEMOLITION complete" in log and not re.search(
        r"SEASON failed|Exception:|Shader error|^wildfire_\w+_failed ", log, re.M), "Incomplete native trial")
    require(log.count("source=demolition_smoke count=1 ") == 2-int(resume), "Missing or duplicate smoke input")
    if resume:
        saved = Reading(source)
        require((opening.tick, opening.cells, opening.air) == (saved.tick, saved.cells, saved.air), "Field changed on load")
    first = None
    peak_signal = signal
    for i in range(1, 11):
        file = folder/f"sample-{i}.timber"
        current, count, smoke, signal = sample(file)
        require(current.tick == opening.tick+i, "Skipped a step")
        if resume and current.tick <= 10:
            original, expected_count, _, expected_signal = sample(previous/f"sample-{current.tick}.timber")
            require(current.air == original.air and current.cells == original.cells and
                    signal == expected_signal and count == expected_count, "Different outcome after restart")
        peak_signal = max(peak_signal, signal)
        if not resume and i == 1:
            require(count == 2 and not smoke, "Expected two quiet charges before triggering")
        else:
            require(count <= remaining, "Demolition replayed")
            if smoke and not first:
                require(count == 1 or resume, "Missing second charge at restart point")
                first = file
        if current.tick >= 6:
            require(count == 0 and not smoke and signal == 0, "Lingering charge, smoke or signal")
        remaining = count
    require(peak_signal > 0, "Expected a sensor response")
    if not resume:
        require(first, "Expected smoke during a pending chain")
        saved = folder/"smoke.timber"
        if not saved.exists():
            with saved.open("xb") as out:
                out.write(first.read_bytes())
        require(digest(saved) == digest(first), "Restart point changed")
    print("Demolition audit passed")


if __name__ == "__main__":
    audit(*map(Path, sys.argv[1:]))
