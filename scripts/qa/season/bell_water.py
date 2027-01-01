"""Account for Fire Bell water without attributing the district's other withdrawals to the crew."""
from collections import Counter, defaultdict, deque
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


@dataclass(frozen=True)
class StorageCredit:
    tank: str
    before: int
    after: int


@dataclass(frozen=True)
class WaterCheckpoint:
    name: str
    stock: dict[str, int]
    carriers: set[str]


@dataclass
class BucketFlow:
    handoffs: list[Handoff] = field(default_factory=list)
    opening: set = field(default_factory=set)
    pickups: list = field(default_factory=list)
    throws: Counter = field(default_factory=Counter)
    deposits: Counter = field(default_factory=Counter)
    carried: dict = field(default_factory=dict)
    events: dict[str, list[str | Handoff]] = field(default_factory=lambda: defaultdict(list))
    credited: dict[tuple[str, int], StorageCredit] = field(default_factory=dict)
    tank_throws: int = 0
    tank_returns: int = 0

    @property
    def uncredited_returns(self):
        return sum(self.deposits.values()) - len(self.credited)

    def single_returns(self):
        """A recalled carrier can deliver once. Every delivery needs an immediate credit."""
        require(all(n == 1 for n in self.deposits.values()), "Repeated water return")
        receipts = {worker: credit for (worker, _), credit in self.credited.items()}
        require(receipts.keys() == self.deposits.keys(), "Missing immediate storage credit")
        return receipts


def audit_water(lines, opening, closing, *, allow_tank, capacities=None, handoffs=(), loaded_workers=(),
                checkpoints=()):
    """Recover each bucket's source and disposition from ordered native stock callbacks."""
    if capacities is None:
        capacities = {owner: 30 for owner in opening}
    require(capacities.keys() == opening.keys() and all(n > 0 for n in capacities.values()),
            "Unknown tank capacity")
    flow = BucketFlow()
    stock = {}
    previous_debit = None
    pending_credit = None
    expected = deque(handoffs)
    saves = deque(checkpoints)
    pending = set(loaded_workers)
    events = deque(lines)
    while events:
        line = events.popleft()
        if line.startswith("checkpoint "):
            require(saves, f"Unexpected {line}")
            saved = saves.popleft()
            require(line == f"checkpoint {saved.name}", f"Expected checkpoint {saved.name}, got {line}")
            require(not pending and pending_credit is None, f"Incomplete transfer at {saved.name}")
            require(stock == saved.stock, f"Water stock disagrees with {saved.name}")
            require(flow.carried.keys() == saved.carriers, f"Bucket carriers disagree with {saved.name}")
            previous_debit = None
            continue
        entry = re.fullmatch(r"(tank|bucket) ([0-9a-f]{32}) (Open|None|Produced|Consumed|Imported|Exported) "
                             r"(\d+) (\d+) (-|[0-9a-f]{32})", line)
        require(entry, "Unreadable stock event")
        kind, owner, change, amount, free, source = entry.groups()
        amount, free = int(amount), int(free)
        require(free <= amount, "Impossible unreserved water")
        if change != "Open":
            require(not pending, "Missing loaded worker at opening")
        # Older observers omit the bell rack. Only the very next
        # callback can prove a transfer into a watched inventory.
        if pending_credit is not None:
            if kind == "tank" and change == "None" and owner in stock and amount == stock[owner] + 1:
                flow.credited[pending_credit] = StorageCredit(owner, stock[owner], amount)
            pending_credit = None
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
            flow.events[owner].append("fill")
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
                flow.events[owner].append(move)
                flow.events[move.receiver].append(move)
            elif change == "Consumed":
                flow.events[owner].append("throw")
                flow.throws[owner] += 1
                flow.tank_throws += from_tank
            else:
                pending_credit = owner, len(flow.events[owner])
                flow.events[owner].append("deposit")
                flow.deposits[owner] += 1
                flow.tank_returns += from_tank
        previous_debit = None

    require(not pending, "Missing loaded worker at opening")
    require(not saves, "Missing water checkpoint")
    require(not expected, "Missing paired bucket transfer")
    require(opening.keys() == stock.keys() and stock == closing, "Tank ledger disagrees with saved stock")
    return flow


def check_buckets(flow, rows, pours):
    """Reconcile worker histories and return the duty steps with storage receipts."""
    hits = Counter(row[1] for row in rows if row[6] != "-")
    require(flow.throws == hits and sum(hits.values()) == len(pours), "Missing paid throws")
    # Stock callbacks and duty observations can visit workers in different
    # orders. For each individual, every full/empty transition must agree.
    active = set()
    credited = set()
    events = defaultdict(list)
    sent = {(m.tick, m.sender): m for m in flow.handoffs}
    received = {(m.tick, m.receiver): m for m in flow.handoffs}
    for tick, worker, _, loaded, _, _, point, *_ in rows:
        key = int(tick), worker
        if loaded == "True" and worker not in active:
            active.add(worker)
            events[worker].append(received.get(key, "fill"))
        elif loaded == "False" and worker in active:
            active.remove(worker)
            if (worker, len(events[worker])) in flow.credited:
                credited.add(key)
            events[worker].append(sent.get(key, "throw" if point != "-" else "deposit"))
    require(events == flow.events and active == flow.carried.keys(),
            "Bucket stock and worker history disagree on transfer order")
    return credited
