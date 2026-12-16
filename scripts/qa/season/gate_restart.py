"""Restart a native flood pulse with an active warehouse fire and high sensor output."""
from pathlib import Path
import re
import sys

from check import Reading, check_archive, check_player, digest, observed_steps, require
from cooling import check_elapsed, decode, projection
from district_weather import first_differences, read_wind
from factory import read_world
from warehouse import check_restart
from warehouse_bell import building_damage
from warehouse_gate import samples


def circuit(world):
    sensor, = [e for e in world["Entities"] if e["Template"] == "Wildfire.HeatSensor.Folktails"]
    gate, = [e for e in world["Entities"] if e["Template"] == "Floodgate.Folktails" and
             e["Components"]["BlockObject"]["Coordinates"] == dict(X=92, Y=75, Z=5)]
    parts = gate["Components"]
    require(parts["Automatable"]["Input"] == sensor["Id"] and parts["Floodgate"]["Height"] == 1
            and parts["Floodgate"]["AutomationHeight"] == 0, "Changed gate connection or heights")
    return sensor["Id"], gate["Id"], sensor["Components"]["Automator"]["State"]


def check_signal(rows, parent, checkpoint):
    # WaterMapNew serializes floating point depths as decimal text. Compare
    # signal decisions and warehouse contact, not the last digit of a ripple.
    def decisions(trace):
        keys = ("step", "heat", "threshold", "signal", "wired", "input", "wet")
        return [tuple(r[key] for key in keys) for r in trace]

    require(rows[0]["signal"] == "On" and rows[0]["input"] == "True" and float(rows[0]["outlet"]) > 0
            and rows[1]["wet"] == "True", "Lost the wave in transit")
    expected = [r for r in parent if int(r["step"]) > checkpoint]
    require(decisions(rows[1:]) == decisions(expected), "Changed sensor, gate or water contact after restart")


def audit(folder, source):
    parent = source.parent
    for trial in (parent, folder):
        check_archive(trial)
    require(source.name == "flowing.timber" and digest(source) == digest(folder/"copy"/(folder.name+".timber"))
            and (parent/"factory-day").read_text() == "paper-flow" and (folder/"warehouse").read_text() == "flow",
            "Expected a copy of the mid-release checkpoint")
    require(check_player(parent) == check_player(folder), "Changed player kit")
    log = (folder/"game.log").read_text()
    require("SEASON finished day=453" in log and not re.search(
        r"SEASON failed|Exception:|Shader error|^wildfire_\w+_failed ", log, re.M), "Native failure")
    before, opening, end = [Reading(f, 128) for f in (source, folder/"opening.timber", folder/"end.timber")]
    require(before.time == opening.time and before.day == 452 and end.time == 453*768
            and before.seed == opening.seed == end.seed, "Different clock or seed")
    original, paused, final = (read_world(path) for path in (source, opening.path, end.path))
    check_restart(original, paused)
    high = circuit(original)
    require(high[2] == "On" and circuit(paused) == high and circuit(final) == (*high[:2], "Off"),
            "Expected a connected high signal on reload and low at dawn")
    require(original["Singletons"]["WaterMapNew"] == paused["Singletons"]["WaterMapNew"],
            "Water changed on paused reload")
    observed = observed_steps(folder, log)
    check_elapsed(opening, end, observed)
    fields = decode((folder/"cooling.bin").read_bytes())
    uninterrupted = decode((parent/"cooling.bin").read_bytes())
    require(projection(opening) == uninterrupted[opening.tick] and list(fields) == [t for _, t in observed]
            and fields[end.tick] == projection(end), "Missing fire observations")
    wind = read_wind((folder/"wind.tsv").read_text(), fields, True)
    reference = read_wind((parent/"wind.tsv").read_text(), uninterrupted, True)
    require(all(w == reference[t] for t, w in wind.items()), "Wind changed between trials")
    rows = samples(log)
    require([int(r["step"]) for r in rows] == [0, *fields], "Incomplete restarted circuit observations")
    check_signal(rows, samples((parent/"game.log").read_text()), opening.tick)
    differences = first_differences({t: cells for t, cells in uninterrupted.items() if t > opening.tick}, fields)
    print("Restart at", opening.tick, "first difference after restart", differences)
    require(not differences and not fields[end.tick] and not building_damage(final), "Different suppression after restart")


if __name__ == "__main__":
    audit(*map(Path, sys.argv[1:]))
