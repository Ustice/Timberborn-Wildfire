"""Reconcile the four crossing tanks and the Fire Bell return rack with saved stock."""
from bell_water import audit_water
from check import require
from saved_stock import stock


def tanks(entities):
    stores = {}
    for entity in entities:
        if entity["Template"] == "SmallTank.Folktails":
            require("Inventory:Stockpile" in entity["Components"], "Missing district tank inventory")
            stores[entity["Id"].replace("-", "")] = stock(entity, "Stockpile").get("Water", 0)
    return stores


def return_stores(entities):
    bell, = [e for e in entities if e["Template"] == "Wildfire.FireBell.Folktails"]
    rack = bell["Id"].replace("-", "")
    stores = tanks(entities)
    stores[rack] = stock(bell, "Wildfire.BucketReturns").get("Water", 0)
    return rack, stores


def store_limits(rack, stores):
    require(len(stores) == 5, "Expected four district tanks and the Fire Bell")
    return {key: 3 if key == rack else 30 for key in stores}


def audit_stores(lines, before, after, *, include_rack, allow_tank, handoffs=(), loaded_workers=(),
                 checkpoints=()):
    if not include_rack:
        # Older ledgers cannot prove where every bucket went.
        return audit_water(lines, tanks(before), tanks(after), allow_tank=allow_tank,
                           handoffs=handoffs, loaded_workers=loaded_workers)
    rack, initial = return_stores(before)
    final_rack, closing = return_stores(after)
    require(rack == final_rack, "Fire Bell changed during response")
    flow = audit_water(lines, initial, closing, allow_tank=allow_tank, capacities=store_limits(rack, initial),
                       handoffs=handoffs, loaded_workers=loaded_workers, checkpoints=checkpoints)
    require(all(source != rack for _, source in flow.pickups), "Drew emergency water from the Fire Bell")
    # Unlike recall, a volunteer can make several trips in one fire.
    require(flow.uncredited_returns == 0, "Missing immediate storage credit")
    return flow
