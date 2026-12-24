"""Check paid mist droplets and the day 80 Folktails street replay."""
from check import require

# The tower points west from (28, 27, 3). Slot zero is the easternmost path.
AREA = 50 * 50
EAST = 28 + 50 * 27 + AREA * 3
STREET = range(EAST, EAST - 6, -1)


def street_ash(air):
    piles = []
    for cell in STREET:
        amount = (air[cell] >> 9) & 7
        require(amount <= 3 and (not amount or (air[cell] >> 12) & 7 == 5), "Wrong street ash amount or grade")
        piles.append(amount)
    return piles


def droplets(charge):
    # MistCurtain packs six two-bit counters under its remaining lifetime.
    return tuple((charge >> (slot * 2)) & 3 for slot in range(6))


def check_cloud(previous, cloud, staffed):
    """Validate one fire step and report whether a fresh spray needs payment."""
    steps, remaining = cloud >> 12, previous >> 12
    if steps == 2:
        require(staffed, "Unstaffed spray")
        require(not remaining, "Started overlapping spray")
        # A blocked path gets nothing. An exposed path can settle ash immediately.
        left = droplets(cloud)
        require(any(left) and max(left) <= 2, "Invalid initial droplet count")
        return True
    require(steps == max(remaining - 1, 0), "Unexpected spray duration")
    if steps == 0:
        require(cloud == 0, "Expired spray retained droplets")
        return False
    for slot, (before, after) in enumerate(zip(droplets(previous), droplets(cloud))):
        require(before - after in (0, 1), f"Invalid droplet change at slot {slot}")
    return False


def paid_columns(row, charge, air):
    require(charge >> 12 == 2 and int(row["state"]) == charge and int(row["water"]) == 3,
            "Paid spray differs from the save")
    piles = street_ash(air)
    smoke = [(air[cell + AREA] >> 3) & 7 for cell in STREET]
    require(max(smoke) < 2, "Expected no remaining plume dense enough to settle")
    require((sum(piles), sum(smoke)) == (int(row["ash"]), int(row["smoke"])), "Wrong saved street totals")
    deposits = 0
    for slot, (pile, left) in enumerate(zip(piles, droplets(charge), strict=True)):
        require(left in (1, 2) and pile >= 2 - left, f"Missing ash or invalid droplets at slot {slot}")
        deposits += 2 - left
    require(deposits, "Paid spray settled no smoke")
    return deposits


def check_payment(rows, charge, air):
    require(len(rows) >= 2 and [int(r["sample"]) for r in rows] == list(range(len(rows))), "Missing spray sample")
    require(all(int(r["water"]) == 4 and int(r["state"]) == 0 for r in rows[:-1]), "Early water debit or spray")
    deposits = paid_columns(rows[-1], charge, air)
    require(int(rows[-1]["ash"]) - int(rows[-2]["ash"]) == deposits, "Wrong fallout from the first spray")


def check_expiry(rows, charge, air):
    require([int(r["sample"]) for r in rows] == [0, 1, 2], "Missing paid mist samples")
    paid_columns(rows[0], charge, air)
    # Smoke injected on load can only settle on the second update. Until
    # then each path must keep its own droplets, even after the shift ends.
    require(int(rows[1]["state"]) == charge - (1 << 12) and int(rows[2]["state"]) == 0,
            "Paid droplets changed paths or expired at the wrong step")
    require(all(int(r["water"]) == 3 for r in rows), "Charged for a saved spray")
