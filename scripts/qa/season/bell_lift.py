"""Verify a one-level bucket lift observed at the two inventory callbacks."""
from math import dist, floor, isfinite, sqrt
import re

from bell_water import Handoff, require


def post(value):
    position = tuple(map(float, value.split(",")))
    require(len(position) == 3 and all(map(isfinite, position)), "Invalid lift coordinates")
    x, y, elevation = position
    center = floor(x) + .5, floor(y) + .5, round(elevation)
    require(dist(position, center) <= .25, "Volunteer outside the post")
    return position, center


def witnessed_lifts(log, *, opening_tick):
    # The field's revision is relative
    # to this load, not to when a volunteer left work or first got water.
    moves = []
    for line in log.splitlines():
        if not line.startswith("BELL_LIFT"):
            continue
        match = re.fullmatch(r"BELL_LIFT revision=([1-9]\d*) from=(\S+) to=(\S+) "
                             r"lower=(\S+) upper=(\S+) clear=(True|False)", line)
        require(match, "Incomplete lift observation")
        revision, sender, receiver, lower, upper, clear = match.groups()
        require(clear == "True", "Unsafe or obstructed bucket lift")
        giver, foot = post(lower)
        taker, top = post(upper)
        require(top[2] == foot[2] + 1 and dist(foot[:2], top[:2]) == 1, "Expected adjacent uphill posts")
        require(dist(giver, taker) <= sqrt(2.5), "Bucket out of reach")
        tick = opening_tick + int(revision)
        require(not moves or moves[-1].tick <= tick, "Unordered lift observations")
        moves.append(Handoff(tick, sender, receiver))
    require(moves, "No witnessed lift")
    return moves


def verify_loaded_relay(opening_tick, original, replay, original_rows, replay_rows):
    """Compare an uninterrupted two-bucket shore relay with a save after its first pass."""
    require(len(original.handoffs) == 2, "Expected two witnessed passes")
    first, second = original.handoffs
    receiver = first.receiver
    require(first.tick <= opening_tick < second.tick and second.receiver == receiver and
            first.sender != second.sender, "Expected a save between passes to the same receiver")
    shore_fills = {(first.sender, "-"), (second.sender, "-")}
    require(not original.opening and len(original.pickups) == 2 and set(original.pickups) == shore_fills,
            "Expected two shore fills before the save")

    def held_at_save(rows):
        workers = {}
        for tick, actor, phase, loaded, owned, bound, *_ in rows:
            if int(tick) <= opening_tick:
                workers[actor] = phase, loaded, owned, bound
        held = {actor for actor, state in workers.items() if state[1] == "True"}
        require(held == {receiver, second.sender} and
                workers[second.sender][0] == "ApproachingFire" and
                workers[receiver][0] in ("ApproachingFire", "AwaitingApplication") and
                all(workers[actor][1:] == ("True", "True", "True") for actor in held),
                "Missing a loaded delivery at the checkpoint")
        require(workers.get(first.sender) == ("Returning", "False", "True", "False"),
                "Missing empty walk home after the first pass")
        return held

    require(held_at_save(original_rows) == held_at_save(replay_rows) == replay.opening,
            "Changed bucket owners at load")
    require(replay.handoffs == [second], "Expected only the outstanding pass")
    require(not replay.pickups, "Withdrew new water during a loaded relay")
    crew = {first.sender, receiver, second.sender}
    for rows in (original_rows, replay_rows):
        require({row[1] for row in rows if row[4] == "True"} == crew,
                "Unexpected volunteer joined the three-worker relay")
    for flow in (original, replay):
        require(flow.throws == {receiver: 2} and not flow.deposits and not flow.carried,
                "Both saved buckets must be spent by the receiver")

    def applications(rows):
        return [(int(tick), actor, point) for tick, actor, _, _, _, _, point, *_ in rows if point != "-"]

    paid = applications(original_rows)
    require(len(paid) == 2 and opening_tick < paid[0][0] < second.tick < paid[1][0] and
            all(actor == receiver for _, actor, _ in paid) and applications(replay_rows) == paid,
            "Changed throw timing, worker or target after load")
