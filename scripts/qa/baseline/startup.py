"""Check the first material reconciliation with and without the loaded layout."""
import argparse
import json
import re
from pathlib import Path

from recording import check_steam_pair
from compare import audit_trial, require, summarize


def opening(rows, log, prime):
    before, marker, after = log.partition("BASELINE start ")
    require(marker and rows[-1].last == 30, "Expected a short opening recording")
    load = re.findall(r"^Load time: (\d+)ms \(scene index: 2\)", before, re.M)
    require(len(load) == 1 and "wildfire_owned_runtime_initialized origin=new_world tick=0 " in before,
            "Expected one newly initialized fire world")
    scheduled = [r for r in rows if r.opportunities]
    require(len(scheduled) == 18 and scheduled[0].first == 1 and scheduled[0].last == 2,
            "Opening fire step not isolated")
    after = after.partition("BASELINE complete ")[0]

    def first(event):
        entries = [line for line in after.splitlines() if line.startswith(event + " tick=1 ")]
        require(len(entries) == 1, "Expected one opening " + event)
        return dict(item.split("=", 1) for item in entries[0].split()[1:])

    plan = first("wildfire_owned_runtime_profile")
    require(plan["layout_change"] == ("None" if prime else "FirstRead") and
            plan["layout_reused"] == str(prime), "Wrong initial layout path")
    require(plan.get("stationary_reconciled") == plan.get("scanned_reconciled") == "False",
            "Opening material reconciliation missing or skipped")
    step = first("wildfire_timberborn_step_profile")
    follow = first("wildfire_timberborn_followup_profile")
    return dict(loadMs=int(load[0]),
                layout=plan["layout_change"], firstMs=round(scheduled[0].ms, 2),
                collections=scheduled[0].collections, planMs=float(plan["plan_ms"]),
                dispatchMs=float(step["dispatch_ms"]), deliveryMs=float(step["delivery_ms"]),
                beaversMs=float(follow["beavers_ms"]), remaining=summarize(scheduled[1:]))


def compare(cold, prime):
    check_steam_pair(cold, prime, roles=("wildfire", "wildfire"))
    trials = {}
    for folder, name in ((cold, "cold"), (prime, "prime")):
        require((folder / "startup").read_text() == name, "Unexpected trial mode")
        trial = audit_trial(folder, "wildfire", end=30)
        if name == "cold":
            original = trial.conditions
        else:
            require(original == trial.conditions, "Mismatched build, display or graphics settings")
        trials[name] = opening(trial.rows, trial.log, name == "prime")
    return trials


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("cold", type=Path)
    parser.add_argument("prime", type=Path)
    args = parser.parse_args()
    print(json.dumps(compare(args.cold, args.prime), indent=2))
