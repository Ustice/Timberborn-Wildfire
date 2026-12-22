"""Account for ash on the ground, in inventories and in transit."""
from ash import field


def stock(rows):
    result = []
    for key, row in rows.items():
        for component, part in row["Components"].items():
            if component.startswith("Inventory:"):
                goods = part.get("Storage", {}).get("Goods", [])
            elif component == "GoodCarrier":
                goods = [part.get("CarriedGood", {}).get("GoodAmount", {})]
            else:
                continue
            for good in goods:
                if good.get("Good") in ("FertileAsh", "ContaminatedAsh"):
                    result.append((key, row["Template"], component, good["Good"], good["Amount"]))
    return result


def total_ash(reading, cargo):
    # Applied doses remain in the transport field. A reservation adds no goods.
    return field(reading) + sum(amount for *_, amount in cargo)
