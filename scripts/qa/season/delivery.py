"""Follow the exact targets of a district's pours in both private copies."""
from struct import Struct

from check import CELLS, Reading, burning_fuel, require
from incident import PINE, checkpoints, trip_timing

TICK, INDEX, CELL = Struct("<q"), Struct("<i"), Struct("<H")


def read(stream, codec):
    data = stream.read(codec.size)
    require(len(data) == codec.size, "Truncated cell trace")
    return codec.unpack(data)[0]


def apply_frame(stream, cells, tick):
    observed = read(stream, TICK)
    require(observed == tick, f"Cell trace skipped or repeated a step, expected {tick} and read {observed}")
    last = -1
    heat_changed = False
    while True:
        index = read(stream, INDEX)
        if index == -1:
            return heat_changed
        require(last < index < len(cells), "Unexpected cell index")
        word = read(stream, CELL)
        require(cells[index] != word, "Redundant cell change")
        if (cells[index] ^ word) & 0xf0:
            heat_changed = True
        cells[index] = word
        last = index


def coordinates(point):
    x, y, z = map(int, point.split(","))
    require(0 <= x < 50 and 0 <= y < 50 and 0 <= z < 33, "Application outside district")
    return x + 50*y + 2500*z


def trace(folder, spread, points):
    saved = {}
    for name in checkpoints(folder):
        reading = Reading(folder/name)
        saved[reading.tick - PINE.hit] = reading.cells
    events = {point: [] for point in points}
    indices = {point: coordinates(point) for point in points}
    cells = [0] * CELLS
    last_heat_change = None
    with (folder/"fire-cells.bin").open("rb") as stream:
        end = max(saved)
        require(max(spread) in (end-1, end), "Unexpected last rendered step")
        for step in range(max(spread)+1):
            if apply_frame(stream, cells, PINE.hit + step):
                last_heat_change = step
            if step in saved:
                require(tuple(cells) == saved[step], "Recorded cells differ from checkpoint")
            require(sum(1 for word in cells if word >= 8192) == spread.get(step), "Live flame count disagrees")
            for point, index in indices.items():
                events[point].append(cells[index])
        require(not stream.read(1), "Unexpected cell data after dawn")
    # Midnight can land exactly on a fire tick. The observer saves and
    # quits before rendering that frame. Only use that actual save here.
    if end not in spread:
        print("terminal state from dawn save", end)
        for point, index in indices.items():
            events[point].append(saved[end][index])
    # Compare the full heat field. Its peak can be constant while it spreads.
    if end not in spread and any((a ^ b) & 0xf0 for a, b in zip(cells, saved[end])):
        last_heat_change = end
    warm = [word for word in saved[end] if word & 0xf0]
    sources = sum(bool(word & 0x1000 and word & 15) for word in warm)
    print("heat last changed", last_heat_change, "warm at dawn", len(warm), "smoke sources", sources)
    return events


def compare_deliveries(control, prepared, spread_a, spread_b, pours):
    # Older trials have only the saved checkpoints.
    if not any((folder/"fire-cells.bin").exists() for folder in (control, prepared)):
        require(not (control/"hold-wind").exists() or trip_timing(control) == 1, "Missing timing traces")
        return
    points = {point for _, point in pours}
    before = trace(control, spread_a, points)
    after = trace(prepared, spread_b, points)
    for step, point in pours:
        a, b = before[point], after[point]
        require(step > 0 and burning_fuel(b[step-1]), f"No burning fuel at {point} before pour at step {step}")
        # Report both pathways. Later suppression can include more pours on this cell.
        print("pour", step, point, "fuel/heat/water/flame before", bands(b[step-1]),
              "on delivery", bands(b[step]), "control", bands(a[step]),
              "next burning", next((i for i in range(step, len(b)) if b[i] >> 13), None),
              "dawn fuel", a[-1] & 15, b[-1] & 15)


def bands(word):
    return word & 15, (word >> 4) & 15, (word >> 10) & 3, word >> 13
