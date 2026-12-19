"""Account for Fire Bell water without attributing the district's other withdrawals to the crew."""
from collections import Counter, deque
from dataclasses import dataclass, field
import re


def require(condition, reason):
    if not condition:
        raise ValueError(reason)


@dataclass(frozen=True)
class Handoff:
    tick: int
    sender: str
    receiver: str

    def __post_init__(self):
        require(self.sender != self.receiver and all(re.fullmatch(r"[0-9a-f]{32}", actor)
                for actor in (self.sender, self.receiver)), "Invalid handoff partners")

    def matches(self, sender, credit):
        return self.sender == sender and credit == f"bucket {self.receiver} None 1 1 -"


@dataclass
class BucketFlow:
    handoffs: list[Handoff] = field(default_factory=list)
    opening: set = field(default_factory=set)
    pickups: list = field(default_factory=list)
    throws: Counter = field(default_factory=Counter)
    deposits: Counter = field(default_factory=Counter)
    carried: dict = field(default_factory=dict)
    tank_throws: int = 0
    tank_returns: int = 0


def audit_water(lines, opening, closing, *, allow_tank, capacities=None, handoffs=(), saved_shore=()):
    """Recover each bucket's source and disposition from ordered native stock callbacks."""
    if capacities is None:
        capacities = {owner: 30 for owner in opening}
    require(capacities.keys() == opening.keys() and all(n > 0 for n in capacities.values()),
            "Unknown tank capacity")
    flow = BucketFlow()
    stock = {}
    previous_debit = None
    expected = deque(handoffs)
    pending = set(saved_shore)
    events = deque(lines)
    while events:
        line = events.popleft()
        entry = re.fullmatch(r"(tank|bucket) ([0-9a-f]{32}) (Open|None|Produced|Consumed|Imported|Exported) "
                             r"(\d+) (\d+) (-|[0-9a-f]{32})", line)
        require(entry, "Unreadable stock event")
        kind, owner, change, amount, free, source = entry.groups()
        amount, free = int(amount), int(free)
        require(free <= amount, "Impossible unreserved water")
        if change != "Open":
            require(not pending, "Missing saved shore bucket at opening")
        if kind == "tank":
            require(owner in opening and source == "-" and amount <= capacities[owner], "Unexpected district tank")
            if change == "Open":
                require(owner not in stock and opening[owner] == amount, "Tank disagrees with opening save")
            else:
                require(owner in stock and stock[owner] != amount, "Missing or repeated tank movement")
            previous_debit = (owner, free) if change == "None" and stock[owner] == amount + 1 else None
            stock[owner] = amount
            continue

        if amount == 1:
            require(owner not in flow.carried and free == 1, "Duplicate or reserved bucket")
            if change == "Open":
                require(owner in pending and source == "-", "Unexpected opening bucket")
                pending.remove(owner)
                flow.opening.add(owner)
                flow.carried[owner] = source
                previous_debit = None
                continue
            if source != "-":
                require(allow_tank, "Drinking water spent without permission")
                require(change == "None" and previous_debit and previous_debit[0] == source,
                        "Bucket lacks a matching one-unit tank debit")
                require(previous_debit[1] * 2 >= capacities[source], "Consumed protected drinking water")
            else:
                require(change == "Produced", "Missing natural water credit")
            flow.pickups.append((owner, source))
            flow.carried[owner] = source
        else:
            require(amount == 0 and source == "-" and owner in flow.carried, "Unexpected empty bucket")
            require(change in ("None", "Consumed"), "Unknown bucket disposition")
            origin = flow.carried.pop(owner)
            from_tank = origin != "-"
            # A pass must be declared independently. Native stock callbacks
            # alone cannot tell us that two volunteers actually met.
            if change == "None" and expected and events and expected[0].matches(owner, events[0]):
                move = expected.popleft()
                require(move.receiver not in flow.carried, "Receiver already holds a bucket")
                events.popleft()
                flow.carried[move.receiver] = origin
                flow.handoffs.append(move)
            elif change == "Consumed":
                flow.throws[owner] += 1
                flow.tank_throws += from_tank
            else:
                flow.deposits[owner] += 1
                flow.tank_returns += from_tank
        previous_debit = None

    require(not pending, "Missing saved shore bucket at opening")
    require(not expected, "Missing paired bucket transfer")
    require(opening.keys() == stock.keys() and stock == closing, "Tank ledger disagrees with saved stock")
    return flow


def check_buckets(flow, rows, pours):
    """Check the stock, executor and application records against each other."""
    hits = Counter(row[1] for row in rows if row[6] != "-")
    require(flow.throws == hits and sum(hits.values()) == len(pours), "Missing paid throws")
    active, fills = set(), Counter()
    for _, worker, _, loaded, *_ in rows:
        if loaded == "True" and worker not in active:
            active.add(worker)
            fills[worker] += 1
        if loaded == "False":
            active.discard(worker)
    expected = Counter(worker for worker, _ in flow.pickups)
    expected.update(move.receiver for move in flow.handoffs)
    expected.update(flow.opening)
    require(fills == expected and active == flow.carried.keys(),
            "Bucket stock disagrees with worker history")
