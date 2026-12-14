"""Measure a first layout preparation in a disposable new fire world."""
import argparse
import json
import re
from pathlib import Path

from compare import audit, require, summarize


def opening(rows, log, prime):
    before, marker, after = log.partition("BASELINE start ")
    require(marker and rows[-1].last == 30, "Expected a short opening recording")
    prepared = re.findall(r"^wildfire_initial_layout_prepared elapsed_ms=([\d.]+)$", log, re.M)
    require(len(prepared) == int(prime), "Unexpected layout preparation")
    load = re.findall(r"^Load time: (\d+)ms \(scene index: 2\)", before, re.M)
    require(len(load) == 1 and "wildfire_owned_runtime_initialized origin=new_world tick=0 " in before,
            "Expected one newly initialized fire world")
    if prime:
        require(0 < float(prepared[0]) < int(load[0]) and
                0 <= before.find("wildfire_initial_layout_prepared ") < before.index("Load time: " + load[0]),
                "Preparation outside loading")
    scheduled = [r for r in rows if r.opportunities]
    require(len(scheduled) == 18 and scheduled[0].first == 1 and scheduled[0].last == 2,
            "Opening fire step not isolated")
    after = after.partition("BASELINE complete ")[0]

    def first(event):
        entries = [line for line in after.splitlines() if line.startswith(event + " tick=1 ")]
        require(len(entries) == 1, "Expected one opening " + event)
        return dict(item.split("=", 1) for item in entries[0].split()[1:])

    plan = first("wildfire_owned_runtime_profile")
    require((plan["layout_change"] == "FirstRead") != prime, "Wrong initial layout path")
    step = first("wildfire_timberborn_step_profile")
    follow = first("wildfire_timberborn_followup_profile")
    return dict(loadMs=int(load[0]), preparationMs=float(prepared[0]) if prime else 0,
                layout=plan["layout_change"], firstMs=round(scheduled[0].ms, 2),
                collections=scheduled[0].collections, planMs=float(plan["plan_ms"]),
                dispatchMs=float(step["dispatch_ms"]), deliveryMs=float(step["delivery_ms"]),
                beaversMs=float(follow["beavers_ms"]), remaining=summarize(scheduled[1:]))


def compare(cold, prime):
    trials = {}
    for folder, name in ((cold, "cold"), (prime, "prime")):
        require((folder / "startup").read_text() == name, "Unexpected trial mode")
        settings, rows = audit(folder, "wildfire", end=30)
        if name == "cold":
            original = settings
        else:
            require(original == settings, "Mismatched build or display")
        trials[name] = opening(rows, (folder / "game.log").read_text(), name == "prime")
    return trials


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("cold", type=Path)
    parser.add_argument("prime", type=Path)
    args = parser.parse_args()
    print(json.dumps(compare(args.cold, args.prime), indent=2))
