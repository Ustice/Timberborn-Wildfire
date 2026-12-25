"""Read native inventory balances from a settlement save."""
from check import require


def stock(entity, inventory="ConstructionSite"):
    goods = entity["Components"].get("Inventory:" + inventory, {}).get("Storage", {}).get("Goods", [])
    amounts = {g["Good"]: g["Amount"] for g in goods}
    require(len(amounts) == len(goods), "Duplicate inventory entry")
    return amounts
