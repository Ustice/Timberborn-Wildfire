"""Account for Fire Bell water without attributing the district's other withdrawals to the crew."""
from collections import Counter
from dataclasses import dataclass, field
import re


def require(condition, reason):
    if not condition:
        raise ValueError(reason)


@dataclass
class BucketFlow:
    pickups: list = field(default_factory=list)
    throws: Counter = field(default_factory=Counter)
    deposits: Counter = field(default_factory=Counter)
    carried: dict = field(default_factory=dict)
    tank_throws: int = 0
    tank_returns: int = 0


def audit_water(lines, opening, closing, *, allow_tank):
    """Recover each bucket's source and disposition from ordered native stock callbacks."""
    flow = BucketFlow()
    stock = {}
    previous_debit = None
    for line in lines:
        entry = re.fullmatch(r"(tank|bucket) ([0-9a-f]{32}) (Open|None|Produced|Consumed|Imported|Exported) "
                             r"(\d+) (\d+) (-|[0-9a-f]{32})", line)
        require(entry, "Unreadable stock event")
        kind, owner, change, amount, free, source = entry.groups()
        amount, free = int(amount), int(free)
        require(free <= amount, "Impossible unreserved water")
        if kind == "tank":
            require(owner in opening and source == "-" and amount <= 30, "Unexpected district tank")
            if change == "Open":
                require(owner not in stock and opening[owner] == amount, "Tank disagrees with opening save")
            else:
                require(owner in stock and stock[owner] != amount, "Missing or repeated tank movement")
            previous_debit = (owner, free) if change == "None" and stock[owner] == amount + 1 else None
            stock[owner] = amount
            continue

        if amount == 1:
            require(owner not in flow.carried and free == 1, "Duplicate or reserved bucket")
            if source != "-":
                require(allow_tank, "Drinking water spent without permission")
                require(change == "None" and previous_debit and previous_debit[0] == source,
                        "Bucket lacks a matching one-unit tank debit")
                require(previous_debit[1] >= 15, "Consumed protected drinking water")
            else:
                require(change == "Produced", "Missing natural water credit")
            flow.pickups.append((owner, source))
            flow.carried[owner] = source
        else:
            require(amount == 0 and source == "-" and owner in flow.carried, "Unexpected empty bucket")
            require(change in ("None", "Consumed"), "Unknown bucket disposition")
            from_tank = flow.carried.pop(owner) != "-"
            if change == "Consumed":
                flow.throws[owner] += 1
                flow.tank_throws += from_tank
            else:
                flow.deposits[owner] += 1
                flow.tank_returns += from_tank
        previous_debit = None

    require(opening.keys() == stock.keys() and stock == closing, "Tank ledger disagrees with saved stock")
    return flow
