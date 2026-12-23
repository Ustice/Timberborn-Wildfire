"""Match both readings of the dispatch clock to the containing native frame."""
import math
import re

from recording import require


def _times(log, event, field, first):
    times = []
    for line in log.splitlines():
        if not line.startswith(event + " "):
            continue
        parts = line.split()[1:]
        values = dict(item.split("=", 1) for item in parts)
        require(len(values) == len(parts) and values.get("tick") == str(first + len(times)),
                "Duplicate field or discontinuous " + event)
        value = values.get(field, "")
        require(re.fullmatch(r"[0-9]+(?:\.[0-9]{1,3})?", value), "Invalid " + field)
        whole, _, fraction = value.partition(".")
        times.append(int(whole) * 1000 + int(fraction.ljust(3, "0")))
    return times


def verify_dispatches(rows, log):
    """TimberbornStepProfile publishes the same rounded duration twice."""
    first = rows[-1].fire.saved_step + 1
    times = _times(log, "wildfire_timberborn_dispatch_completed", "elapsed_ms", first)
    require(len(times) == rows[-1].step, "Missing dispatch timings")
    profiles = _times(log, "wildfire_timberborn_step_profile", "dispatch_ms", first)
    require(times == profiles, "Dispatch profile mismatch")
    for row in rows:
        if not row.opportunities:
            continue
        # Add integer microseconds before allowing half a microsecond per reading.
        window = times[row.step - row.opportunities:row.step]
        require((sum(window) - .5 * len(window)) / 1000 <= row.ms,
                f"Dispatch outside native frame at {row.last}")
    return [us / 1000 for us in times]


def _check_lifecycle(plan, dispatch):
    # These adjacent spans sit inside advance. History and bindings are
    # already inside snapshot, and worker timers overlap the native read.
    keys = ("snapshot_ms", "capture_ms", "membership_ms", "plan_ms", "reread_ms", "verify_ms")
    parts = [float(plan[key]) for key in keys if key in plan]
    advance = float(plan.get("advance_ms", -1))
    require(all(math.isfinite(ms) and ms >= 0 for ms in parts) and
            math.fsum(parts) <= advance + .0005 * (1 + len(parts)) and advance <= dispatch + .001,
            "Lifecycle timings outside advance or dispatch")
    count = int(plan.get("gc_collections", -1))
    require(count >= 0, "Missing or invalid lifecycle collection count")
    return count


def collection_windows(rows, plans, durations):
    """Recorder samples GC.MaxGeneration. Lifecycle samples generation zero."""
    require(len(plans) == len(durations) == rows[-1].step, "Incomplete lifecycle or dispatch timings")
    counts = [_check_lifecycle(plan, ms) for plan, ms in zip(plans, durations)]
    result = dict(singleSteps=0, frameOnly=0, lifecycleOnly=0, both=0, peak=None)
    peak = -1
    for row in rows:
        if row.opportunities != 1:
            continue
        result["singleSteps"] += 1
        count = counts[row.step - 1]
        if not (row.collections or count):
            continue
        if row.collections and count:
            result["both"] += 1
        elif row.collections:
            result["frameOnly"] += 1
        else:
            result["lifecycleOnly"] += 1
        if row.ms > peak:
            peak = row.ms
            duration = durations[row.step - 1]
            result["peak"] = dict(tick=row.fire.saved_step + row.step, nativeTick=row.last,
                                  frameMs=round(peak, 3), dispatchMs=duration,
                                  outsideDispatchMs=round(max(0, peak - duration), 3),
                                  frameCollections=row.collections, lifecycleCollections=count)
    return result
