"""Validate and measure nested native capture clocks before grouping frame intervals."""
import math
from dataclasses import dataclass

from recording import require


def duration(value):
    ms = float(value)
    require(math.isfinite(ms) and ms >= 0, "Invalid stage time")
    return ms


def binding_range(span, total):
    require(span and span.count(",") == 2, "Incomplete binding range")
    first, last, thread = span.split(",")
    begin, end = duration(first), duration(last)
    require(begin <= end <= total and thread in ("caller", "worker"), "Invalid binding range")
    return begin, end, thread


def live_overlap(ranges, start, end):
    """Measure time with at least one or at least two workers, counting each interval once."""
    events = []
    for begin, finish, role in ranges:
        if role == "worker" and begin < end and finish > start:
            events.append((max(begin, start), 1))
            events.append((min(finish, end), -1))

    previous = start
    active = overlap = shared = 0
    for time, change in sorted(events):
        if active >= 1:
            overlap += time - previous
        if active >= 2:
            shared += time - previous
        active += change
        previous = time
    return dict(bindingLiveOverlap=overlap, bindingLiveBoth=shared)


RANGE_KEYS = ("native_left", "native_middle", "native_right")


def binding_ranges(plan, total, live, tail, worker):
    """Separate work overlapping live checks from work during the join."""
    if not any(key in plan for key in RANGE_KEYS):
        return {}
    spans = (plan.get("native_left"), plan.get("native_right"))
    if "native_middle" in plan:
        spans += (plan["native_middle"],)
    if spans == ("-", "-"):
        require(total == 0 and int(plan.get("plant_parallel", 0)) == 0, "Missing ranges during binding checks")
        return dict(bindingLiveOverlap=0, bindingLiveBoth=0, bindingTailRead=0,
                    bindingTailInline=0, bindingTailGap=0, bindingTailReturn=0)

    # The range starts, ends and durations are rounded independently.
    ranges = sorted(binding_range(span, total) for span in spans)
    longest = max(end - begin for begin, end, _ in ranges)
    require(abs(longest - worker) <= .002, "Binding range duration mismatch")
    live_end = total - tail
    inline = [(begin, end) for begin, end, role in ranges if role == "caller"]
    require(all(begin + .002 >= live_end for begin, _ in inline), "Caller range overlaps live checks")
    for first, second in zip(inline, inline[1:]):
        require(first[1] <= second[0], "Overlapping caller ranges")

    return {**live_overlap(ranges, max(0, live_end - live), live_end), **join_tail(ranges, live_end, total)}


def join_tail(ranges, start, total):
    # Clip to the tail. Advance the cursor only over time we haven't already counted.
    cursor = start
    read = on_caller = 0
    for begin, end, role in ranges:
        read += max(0, end - max(cursor, begin))
        cursor = max(cursor, end)
        if role == "caller":
            on_caller += max(0, end - max(start, begin))
    return dict(bindingTailRead=read, bindingTailInline=on_caller,
                bindingTailGap=max(0, cursor - start - read), bindingTailReturn=total - cursor)


def binding_costs(plan):
    """The longest managed range can overlap live checks. Count each wall-clock span once."""
    split = ("native_bindings_ms", "native_live_ms", "native_join_tail_ms")
    if not any(key in plan for key in (*split, *RANGE_KEYS)):
        if "plant_worker_ms" not in plan:
            return {}
        # Older traces may lack the walk or both inner capture clocks.
        window = plan.get("native_body_walk_ms", plan.get("native_bodies_ms", plan["capture_ms"]))
        worker = duration(plan["plant_worker_ms"])
        require(worker <= duration(window), "Binding worker outside native read")
        return dict(bindingWorker=worker)

    walk = duration(plan.get("native_body_walk_ms", "nan"))
    total, live, tail = (duration(plan.get(key, "nan")) for key in split)
    worker = duration(plan.get("plant_worker_ms", "nan"))
    require(max(worker, live, tail) <= total <= walk and live + tail <= total + .002,
            "Binding checks exceed their enclosing stage")
    return dict(bindingWorker=worker, bindings=total, bindingLive=live, bindingTail=tail,
                walkOutsideBindings=walk - total, **binding_ranges(plan, total, live, tail, worker))


def read_costs(plan):
    """Nested elapsed times for one step. The field worker joins before world assembly."""
    capture, reread = duration(plan["capture_ms"]), duration(plan["reread_ms"])
    costs = dict(capture=capture + reread, plan=duration(plan["membership_ms"]) + duration(plan["plan_ms"]))
    if any(key in plan for key in ("native_bodies_ms", "native_environment_ms", "native_body_walk_ms")):
        bodies = duration(plan.get("native_bodies_ms", "nan"))
        environment = duration(plan.get("native_environment_ms", "nan"))
        require(bodies + environment <= capture + .002, "Inner capture timers exceed capture time")
        costs.update(bodies=bodies, environment=environment)
    if "native_body_walk_ms" in plan:
        walk = duration(plan.get("native_body_walk_ms", "nan"))
        body_verify = duration(plan.get("native_bodies_verify_ms", "nan"))
        environment_verify = duration(plan.get("native_environment_verify_ms", "nan"))
        require(walk <= costs["bodies"] and body_verify + environment_verify <= reread + .002,
                "Native body walk or verification exceeds its enclosing stage")
        costs.update(bodyWalk=walk, bodyAssembly=costs["bodies"] - walk,
                     bodyVerify=body_verify, environmentVerify=environment_verify)
    if "native_field_worker_ms" in plan:
        elapsed = duration(plan["native_field_worker_ms"])
        require(elapsed <= capture + .001, "Field worker outside capture")
        costs["fieldWorker"] = elapsed
        if "environment" in costs:
            window = costs["environment"] + costs.get("bodyWalk", costs["bodies"])
            require(elapsed <= window + .002, "Field worker outside native read")
            costs["fieldOverlapMin"] = max(0, elapsed - costs["environment"])
    costs.update(binding_costs(plan))
    return costs


@dataclass(frozen=True)
class NativeRead:
    reused: bool
    costs: dict[str, float]


def validate_reads(plans):
    """A legacy trace can omit nested clocks. Within one trace coverage must agree."""
    measured = []
    for plan in plans:
        require(plan.get("layout_reused") in ("True", "False"), "Invalid layout flag")
        costs = read_costs(plan)
        require(not measured or costs.keys() == measured[0].costs.keys(), "Incomplete native timing coverage")
        measured.append(NativeRead(plan["layout_reused"] == "True", costs))
    return measured
