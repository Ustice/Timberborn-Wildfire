"""Decode per-owner damage without dropping zero-loss records or merging families."""
import base64
from typing import NamedTuple

from check import require


class BurnDamage(NamedTuple):
    points: int
    last_damaged_tick: int


def burn_damage(runtime):
    damage = {}
    for line in runtime["Snapshot"].splitlines():
        if not line.startswith("BURN\t"):
            continue
        _, encoded, amount, tick = line.split("\t")
        key = base64.b64decode(encoded, validate=True).decode()
        require(key not in damage, "Duplicate burn damage owner")
        hit = BurnDamage(int(amount), int(tick))
        require(0 <= hit.points < 2**31 and 0 <= hit.last_damaged_tick < 2**32, "Invalid burn damage")
        damage[key] = hit
    return damage


def building_damage(world):
    """Keep the last hit with each damaged owner across reload and reconstruction."""
    damage = burn_damage(world["Singletons"]["WildfireRuntime"])
    return {key: hit for key, hit in damage.items()
            if hit.points and key.startswith(("structure:entity:", "stockpile:entity:"))}


def tree_damage(runtime):
    prefix = "tree_cuttable:entity:"
    return {key.removeprefix(prefix): hit for key, hit in burn_damage(runtime).items() if key.startswith(prefix)}
