"""Compare a smoke-blocked keeper with the same incident after separating alarm coverage from travel."""
import re
import sys
from pathlib import Path

from bridge import deliveries, single_alarm
from district import compare_spread
from recall import PINE, Reading, digest, history, require


def trial(folder, *, original):
    require(all((folder/name).read_text() == "1" for name in ("bell-haze", "hill-bridge")) and
            not (folder/"repeat-bell").exists(), "Expected a single bridge alarm with simulated smoke")
    result = single_alarm(folder)
    log = (folder/"game.log").read_text().split("SEASON finished day=81")[0]
    door = re.findall(r"^BELL_HAZE (\d+) keeper=(\w+) doorSafe=(\w+)$", log, re.M)
    require(door == [(str(PINE.hit+t), "True", str(t in (0, 10))) for t in range(11)],
            "Unexpected door safety or keeper attendance")
    messages = [(int(t)-PINE.hit, status) for t, status in
                re.findall(r"^DISTRICT tick=(\d+) staff=1 keeper=True status=(.+)$", log, re.M)]
    wait = "On watch. No fire can be reached safely within range." if original else \
        "Volunteers need a safe path to the fire."
    opening = 10 if original else 4
    require([(t, status) for t, status in messages if 1 <= t < opening] == [(1, wait)],
            "Unexpected standby while blocked")
    require((opening, "Calling volunteers from nearby workplaces.") in messages, "Missing call")
    starts = history(log)
    require(starts[0][0] == opening, "Unexpected first departure")
    trips = deliveries(folder, result, None)
    require(trips and (original or trips[0][0] < 10), "No water before the door cleared")
    print("First departure and first pour", opening, trips[0][0])
    first = Reading(folder/"fire-16320.timber")
    return result, (first.cells, first.air, first.tick, first.time, first.phase, result.setup)


def compare(before, after):
    for name in ("probe/ComputeShaders/wildfire_compute_mac", "copy/{}.timber"):
        require(digest(before/name.format(before.name)) == digest(after/name.format(after.name)),
                "Different input " + name)
    baseline, old = trial(before, original=True)
    revised, new = trial(after, original=False)
    require(old == new, "Different opening field, time or staffing")
    compare_spread(before, after, baseline, revised)
    print("Previously lost and alive now", len(baseline.deaths & revised.alive),
          "newly lost and previously alive", len(revised.deaths & baseline.alive))


if __name__ == "__main__":
    compare(*map(Path, sys.argv[1:]))
