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
    # For the ignition-start trial only. The field's revision is relative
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
