"""Compare two clocks on the same Iron Teeth station layout and drought roll."""
import re
import sys
from pathlib import Path

from check import Reading, digest, require
from ironfire import HIT, LATE, PINE, audit
from restock import station_state
from warden_sprays import committed_ticks, water_targets


def observe(folder, source, rate, near):
    require((folder / "pine-road").exists() == near, "Different roads")
    require((folder / "settlement-drying").exists() == (rate == 1), "Wrong drying mode")
    require((folder / "season-clock").exists() == (rate == 1), "Wrong fire clock")
    frames = audit(folder, source)
    hit = HIT * rate
    log = (folder / "game.log").read_text()
    access = "(67, 56, 16)" if near else "(66, 64, 16)"
    require(f"access={access}" in log and "DISTRICT cleared=9 template=Kohlrabi" in log, "Wrong station")
    if near:
        require(log.count("DISTRICT added=Path ") == 6 and log.count("DISTRICT added=Platform.IronTeeth ") == 3
                and "DISTRICT cleared=3 template=Kohlrabi" in log and "DISTRICT cleared=1 template=RuinColumnH1" in log,
                "Unexpected approach to the near site")
    roll, = re.findall(r"^wildfire_natural_ignition_opportunity tick=\d+ (.*)$", log, re.M)
    require("sampled=64 " in roll and "dead_vegetation=2 " in roll and "wet=8 " in roll and
            frames[hit][-1] == PINE, "Different ignition sample")
    save = folder / f"fire-{hit}.timber"
    state = Reading(save, 128)
    require(state.time == 216 * 768 + 250 and state.cells[PINE] & 15 == 8, "Unexpected ignition time or fuel")
    tower, stored, workers = station_state(save)
    require(stored == 1 and not workers, "Station not ready at ignition")
    require(station_state(folder / "end.timber") == (tower, 1, {}), "Station not ready at dawn")

    age = duration(log, hit)
    fuel = Reading(folder / "end.timber", 128).cells[PINE] & 15
    check_response(log, hit, age, fuel, near)
    return state, roll


def duration(log, hit):
    # The renderer can skip a sample. Count the actual transitions in the native consumer.
    changes = [(int(t) - hit, int(start), int(stop)) for t, start, stop in re.findall(
        r"^wildfire_timberborn_delta_consumer_completed tick=(\d+) .*? started_burning=(\d+) stopped_burning=(\d+) ",
        log, re.M) if start != "0" or stop != "0"]
    require(len(changes) == 2 and changes[0] == (0, 1, 0) and changes[1][1:] == (0, 1), "Expected one pine fire")
    return changes[1][0]


def check_response(log, hit, age, fuel, near):
    ticks = committed_ticks(log)
    require(water_targets(log, ticks) == ([PINE] if near else []), "Unexpected pine target")
    sprays = [t - hit for t in ticks]
    print("Fire out after", age, "steps, sprays", sprays, "pine fuel at dawn", fuel)
    if near:
        # A render can skip the wait phase. Verify both native transitions on the same beaver.
        receipts = re.findall(rf'^wildfire_warden beaver=(\S+) phase=(AwaitingApplication|Returning) cell={PINE} '
                              r'status="(Applying water|Water applied)"$', log, re.M)
        require(len(receipts) == 2 and receipts[0][0] == receipts[1][0] and
                [event[1:] for event in receipts] == [("AwaitingApplication", "Applying water"), ("Returning", "Water applied")],
                "Missing application receipt")
        require(sprays == [age] and "phase=Approaching loaded=True" in log and
                "panel=Carrying water to the fire." in log and "panel=Returning from the fire." in log,
                "Expected the Warden to carry and apply one charge")
        require(0 < fuel <= 8, "No fuel left after the spray")
    else:
        require(not sprays and fuel == 0, "Unexpected protection outside station range")
        if " panel=" in log:  # Earlier captures predate the detached station fragment.
            check_distant_panel(log, hit, age)


def check_distant_panel(log, hit, age):
    statuses = re.findall(r"^WARDEN tick=(\d+) staff=1 stock=1 .*? panel=(.*)$", log, re.M)
    watch = "On watch. No active fires."
    distant = "All active fires are outside this station’s range."
    require([msg for _, msg in statuses] == [watch, distant, watch] and
            int(statuses[0][0]) < hit <= int(statuses[1][0]) < hit + age <= int(statuses[2][0]),
            "Unexpected station message during a distant fire")


def compare(source, slow, normal):
    require(digest(source) == LATE, "Expected the day 216 dawn")
    bundle = "probe/ComputeShaders/wildfire_compute_mac"
    require(digest(slow / bundle) == digest(normal / bundle), "Different compute bundles")
    near = (slow / "pine-road").exists()
    a, roll = observe(slow, source, 1, near)
    b, other = observe(normal, source, 3, near)
    require(roll == other, "The ignition sample summary changed")
    require(a.cells == b.cells and a.air == b.air, "Fields differed at ignition")
    print("Matched all", len(a.cells), "packed cells and transport at ignition, settlement update 250")


if __name__ == "__main__":
    compare(*map(Path, sys.argv[1:]))
