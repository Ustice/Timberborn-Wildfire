"""Account for ash on the ground, in inventories and in transit."""


def field(reading):
    return sum((word >> 9) & 7 for word in reading.air)


def ash_goods(components):
    # A capacity reservation or a job in transit never adds a second unit.
    for component, part in components.items():
        if component.startswith("Inventory:"):
            goods = part.get("Storage", {}).get("Goods", [])
        elif component == "GoodCarrier":
            goods = [part.get("CarriedGood", {}).get("GoodAmount", {})]
        else:
            continue
        for good in goods:
            if good.get("Good") in ("FertileAsh", "ContaminatedAsh"):
                yield component, good["Good"], good["Amount"]


def has_ash_claim(components):
    return any(claim["GoodAmount"]["Good"] in ("FertileAsh", "ContaminatedAsh") or
               claim["Inventory"].endswith(":Wildfire.FertileAshOutput")
               for claim in components.get("GoodReserver", {}).values())


def stock(rows):
    return [(key, row["Template"], component, grade, amount)
            for key, row in rows.items()
            for component, grade, amount in ash_goods(row["Components"])]


def total_ash(reading, cargo):
    # Applied doses remain in the transport field. A reservation adds no goods.
    return field(reading) + sum(amount for *_, amount in cargo)
