"""Follow fixed Warden Station deliveries in the day 216 and 217 Iron Teeth saves."""
from collections import Counter
from dataclasses import dataclass
from pathlib import Path
import sys

from check import Reading, check_package, digest, require
from saved_stock import stock
from waterfalls import POST, entities

STORE = "Wildfire.WardenStation"
FOAM = "WildfireFoam"


@dataclass(frozen=True)
class Delivery:
    station: str
    worker: str
    workplace: str
    good: str
    units: int
    source: str | None  # None after pickup.

    @property
    def assigned(self):
        return self.workplace == self.station


def fixed(claim):
    require(claim.get("FixedAmount") is True and claim.get("ConsumeGood") is False,
            "Expected a fixed transfer without consumption")
    require(isinstance(claim.get("Inventory"), str) and type(claim["GoodAmount"]["Amount"]) is int,
            "Invalid supply reservation")
    return claim["GoodAmount"]


def pickup(components, load):
    # The worker has either a stock claim or the actual goods, never both.
    claim = components["GoodReserver"].get("StockReservation")
    if claim is not None:
        require("GoodCarrier" not in components and fixed(claim) == load, "Mismatched supply pickup")
        return claim["Inventory"]
    cargo = components.get("GoodCarrier", {}).get("CarriedGood", {})
    require(cargo.get("GoodAmount") == load and cargo.get("Type") == "Unavailable",
            "Station capacity without the corresponding load")
    return None


def deliveries(actors):
    post, = (e for e in actors.values() if e["Template"] == POST)
    target = post["Id"] + ":" + STORE
    incoming = []
    booked = Counter()
    for actor in actors.values():
        c = actor["Components"]
        capacity = c.get("GoodReserver", {}).get("CapacityReservation", {})
        if capacity.get("Inventory") != target:
            continue
        load = fixed(capacity)
        good, units = load["Good"], load["Amount"]
        require(good in ("Water", FOAM) and units > 0, "Unexpected station load")
        workplace = c.get("Worker", {}).get("Workplace")
        require(workplace in actors, "Missing delivery workplace")
        source = pickup(c, load)
        if source is not None:
            owner, _, inventory = source.partition(":")
            require(owner in actors and owner != post["Id"], "Unknown or circular supply source")
            booked[source, good] += units
            require(booked[source, good] <= stock(actors[owner], inventory).get(good, 0),
                    "Station trips overbooked their source")
        incoming.append(Delivery(post["Id"], actor["Id"], workplace, good, units, source))
    return post, incoming


def check_crossing(actors, point, solo):
    post, incoming = deliveries(actors)
    depot, = (e for e in actors.values() if e["Components"].get("SingleGoodAllower", {}).get("AllowedGood") == FOAM)
    require(post["Components"][STORE]["ReserveTarget"] == 16, "Changed target at the crossing")
    stored = stock(post, STORE)
    foam = stock(depot, "Stockpile").get(FOAM, 0)
    water = 7 if solo else 11
    if point == "final":
        require(not incoming and not foam and stored == {"Water": 5 + water, FOAM: 4}, "Incomplete resupply")
        return post["Id"], depot["Id"], None

    trip, = incoming
    require(trip.assigned if solo else actors[trip.workplace]["Template"] == "HaulingPost.IronTeeth",
            "Wrong carrier at the crossing")
    if point == "moving":
        require(stored == {"Water": 5} and foam == 4 and (trip.good, trip.units) == (FOAM, 4) and
                trip.source == depot["Id"] + ":Stockpile", "Expected all four foam cartridges still booked at the depot")
    else:
        require(point == "smoky" and stored == {"Water": 5, FOAM: 4} and not foam and
                (trip.good, trip.units, trip.source) == ("Water", water, None), "Expected water in transit")
    return post["Id"], depot["Id"], trip


def checkpoint(path, tick, solo):
    require(Reading(path, 128).tick == tick, f"Unexpected crossing tick in {path.name}")
    return check_crossing(entities(path), path.stem, solo)


def audit(folder, solo, resume=None):
    receipt = check_package(folder, "SeasonObserver")
    moving = folder / "moving.timber"
    post, depot, first = checkpoint(moving, 1276, solo)
    if resume:
        require(check_package(resume, "SeasonObserver") == receipt, "Changed package on restart")
        require(digest(moving) == digest(resume / "copy" / (resume.name + ".timber")), "Changed booking on restart")
        folder = resume
    start = 1276 if resume else 1271
    second_post, second_depot, second = checkpoint(folder / "smoky.timber", start + 22, solo)
    final_post, final_depot, _ = checkpoint(folder / "final.timber", start + 53, solo)
    require(post == second_post == final_post and depot == second_depot == final_depot, "Changed station or depot")
    require(not solo or first.worker == second.worker, "Different Warden on the water trip")
    print("Verified four foam at source, then", second.units, "water carried and delivered")


if __name__ == "__main__":
    role, trial, *reloads = sys.argv[1:]
    require(role in ("warden", "haulers") and len(reloads) <= 1, "Expected warden|haulers TRIAL [RESUME]")
    audit(Path(trial), role == "warden", *map(Path, reloads))
