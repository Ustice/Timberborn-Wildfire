"""Reconcile native kohlrabi movements with every inventory checkpoint on the farm."""
from collections import Counter
from dataclasses import dataclass
import re

from check import Reading, require
from deck import world

SITES = {"farm": "Inventory:SimpleOutputInventory", "store": "Inventory:Stockpile"}
SITE = r"(farm|store) (\d+,\d+,\d+)"
BALANCE = re.compile(rf"FOOD (open|close) {SITE} stock=(\d+)")
MOVEMENT = re.compile(rf"FOOD move {SITE} day=(\d+) time=(\S+) amount=(-?\d+) stock=(\d+) type=(\w+)")


def saved_stocks(file):
    _, entities = world(file)
    stocks = {}
    for entity in entities.values():
        parts = entity["Components"]
        for kind, name in SITES.items():
            goods = parts.get(name, {}).get("Storage", {}).get("Goods", [])
            units = sum(g["Amount"] for g in goods if g["Good"] == "Kohlrabi")
            if not units:
                continue
            position = parts["BlockObject"]["Coordinates"]
            key = kind, ",".join(str(position[a]) for a in "XYZ")
            require(key not in stocks, "Overlapping stores")
            stocks[key] = units
    return stocks


# Keep food consumed at farmhouses separate from stockpile demand. A
# transfer can still be on the road when a checkpoint is written.
EVENTS = {
    ("farm", "Produced", True): "produced",
    ("farm", "Consumed", False): "farm_meals",
    ("farm", "None", False): "picked_up",
    ("store", "None", True): "delivered",
    ("store", "Consumed", False): "store_meals",
}


@dataclass(frozen=True)
class Dawn:
    day: int
    farm: int
    store: int
    produced: int = 0
    farm_meals: int = 0
    picked_up: int = 0
    delivered: int = 0
    store_meals: int = 0

    @property
    def in_transit(self):
        return self.picked_up - self.delivered


class FoodLedger:
    def __init__(self):
        self.stock = {}
        self.closed = set()
        self.totals = Counter()
        self.previous = 219

    def record(self, line):
        balance = BALANCE.fullmatch(line)
        if balance:
            action, kind, site, count = balance.groups()
            key = kind, site
            if action == "open":
                require(key not in self.stock and not self.closed, "Duplicate or late store")
                self.stock[key] = int(count)
            else:
                require(key not in self.closed and self.stock.get(key) == int(count), "Closing stock mismatch")
                self.closed.add(key)
            return
        move = MOVEMENT.fullmatch(line)
        require(move and not self.closed, "Malformed or late food event")
        kind, site, day, time, amount, count, reason = move.groups()
        key = kind, site
        when = int(day) + float(time)
        delta = int(amount)
        require(self.previous <= when <= 223 and 0 <= float(time) <= 1, "Out-of-order event")
        require(key in self.stock and delta and self.stock[key] + delta == int(count), "Stock change mismatch")
        category = EVENTS.get((kind, reason, delta > 0))
        require(category, "Unexpected kohlrabi source or destination: " + line)
        self.stock[key] = int(count)
        self.previous = when
        self.totals[category] += abs(delta)
        require(self.totals["delivered"] <= self.totals["picked_up"], "Delivery without a pickup")

    def verify(self, file):
        require({key: n for key, n in self.stock.items() if n} == saved_stocks(file),
                f"Food inventory mismatch at {file.stem}")
        return {kind: sum(n for (role, _), n in self.stock.items() if role == kind) for kind in SITES}


def audit_food(folder, finish=223):
    ledger = FoodLedger()
    days = {}
    log = (folder/"game.log").read_text()
    for line in log.splitlines():
        if line.startswith("FOOD "):
            ledger.record(line)
            continue
        saved = re.match(r"SEASON (selected|satchel|applied|ripe|removed|day-\d+|end) day=(\d+) ", line)
        if not saved:
            continue
        tag, day = saved.groups()
        file = folder/(tag+".timber")
        stock = ledger.verify(file)
        if tag in ("selected", "end") or tag.startswith("day-"):
            require(Reading(file, 128).time == int(day)*768, "Off-dawn food checkpoint")
            require(day not in days, "Duplicate dawn")
            days[day] = Dawn(int(day), **stock, **ledger.totals)
            require(ledger.previous <= int(day), "Movement beyond checkpoint")
            ledger.previous = int(day)
    require(list(days) == [str(day) for day in range(219, finish + 1)], "Incomplete observation")
    require(ledger.closed == set(ledger.stock) and sum(k == "farm" for k, _ in ledger.stock) == 2,
            "Missing farm or incomplete inventory history")
    opening = days["219"]
    require(opening == Dawn(219, farm=0, store=79), "Unexpected starting inventory")
    for row in days.values():
        require(row.farm == opening.farm + row.produced - row.picked_up - row.farm_meals and
                row.store == opening.store + row.delivered - row.store_meals, "Unexplained stock")
        print(row, "in transit", row.in_transit)
    return list(days.values())


def field_map(folder):
    """Return the first dawn without each original plant. Replanting cannot reset a plot."""
    _, entities = world(folder/"opening.timber")
    tiles = {}
    houses = set()
    for key, entity in entities.items():
        template = entity["Template"]
        if template not in ("Kohlrabi", "FarmHouse.IronTeeth"):
            continue
        p = entity["Components"]["BlockObject"]["Coordinates"]
        require(60 <= p["X"] <= 74 and 50 <= p["Y"] <= 74 and p["Z"] == 16, "Changed field bounds")
        site = (p["Y"] - 50)*15 + p["X"] - 60
        if template == "Kohlrabi":
            tiles[key] = site
        else:
            houses.add(site)
    require(len(set(tiles.values())) == len(tiles) == 109 and len(houses) == 2 and
            houses.isdisjoint(tiles.values()), "Unexpected plots or farmhouses")
    grid = ["."] * 375
    for site in houses:
        grid[site] = "F"
    for site in tiles.values():
        grid[site] = "0"
    for day, tag in enumerate(("day-220", "day-221", "day-222", "end"), 1):
        _, now = world(folder/(tag+".timber"))
        for key, site in tiles.items():
            if key in now:
                require(grid[site] == "0" and now[key]["Template"] == "Kohlrabi", "Plant reappeared")
            elif grid[site] == "0":
                grid[site] = str(day)
    return "".join(grid)
