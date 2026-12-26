"""The day 216 Air Quality Sensor, shared shaft and Smoke Fan motor."""
from itertools import product

from check import require
from deck import at

SENSOR = (71, 59, 16)


def sensor_peaks(air):
    # LocalReadings.AirQuality takes independent maxima over a radius
    # of two on each axis. This sensor sits well inside the 128-wide map.
    box = [range(center - 2, center + 3) for center in SENSOR]
    smoke = contamination = 0
    for x, y, z in product(*box):
        word = air[x + 128 * (y + 128 * z)]
        smoke = max(smoke, (word >> 3) & 7)
        contamination = max(contamination, (word >> 6) & 7)
    return smoke, contamination


def check_wire(entities, connected, taint=False, threshold=3, *, smoke=0, contamination=0):
    sensor = at(entities, "Wildfire.AirQualitySensor.IronTeeth", *SENSOR)
    data = sensor["Components"]["Wildfire.AirQualitySensor"]
    expected = ("Contamination", 1) if taint else ("Smoke", threshold)
    require((data["Metric"], data["Threshold"]) == expected and data["Mode"] == "GreaterOrEqual",
            "Unexpected Air Quality Sensor settings")
    fan = at(entities, "Wildfire.SmokeFan.IronTeeth", 70, 56, 16)
    source = fan["Components"].get("Automatable", {}).get("Input")
    require(source == (sensor["Id"] if connected else None), "Wrong fan input")
    require((data.get("Smoke"), data.get("Contamination")) == (smoke, contamination),
            "Unexpected saved air readings")
    measurement = contamination if taint else smoke
    state = "On" if measurement >= data["Threshold"] else "Off"
    require(sensor["Components"]["Automator"]["State"] == state, "Unexpected saved automation signal")
    return sensor["Id"]


def circuit(rows, automatic, final, *, taint=False, fire_threshold=None):
    require(len(rows) == 31, "Incomplete circuit")
    shaft = []
    for i, row in enumerate(rows):
        if taint:
            require(row.get("taint") == (5 if row["smoke"] else 0), "Missing or mixed contamination")
        active = row["taint"] >= 1 if taint else row["smoke"] >= (fire_threshold or 3)
        require(row["circuit"] == i and 0 <= row["smoke"] <= 7 and row["signal"] == int(active),
                "Invalid sensor output")
        supply, demand, load = row["supply"], row["demand"], row["input"]
        require(0 < supply < 500 and load in (0, 50) and demand == 500 + load, "Wrong circuit load")
        # FanWatch reads both in the same callback. Counting cycles alone
        # misses a one-step stop during the second smoke plume.
        if automatic:
            require(bool(load) == active, f"The automatic fan demand did not follow the sensor at sample {i}")
        else:
            require(load == 50, f"Fixed fan stopped at sample {i}")
        require(0 <= row["credit"] < 1000, "Invalid circuit credit")
        shaft.append(round(1000 * supply / demand) if load else 0)
    # The final save in these trials has a clean sensor. The earliest
    # smoke-only traces omitted the contamination column.
    require(rows[-1]["smoke"] == rows[-1].get("taint", 0) == 0, "Sensor did not clear before the save")
    require(rows[-1]["credit"] == final, "Circuit credit lost on save")
    if fire_threshold is not None:
        # A single warehouse fire can sustain smoke across the whole middle
        # of the run. The two-pulse timing test below only fits injected smoke.
        require(all(row["taint"] == 0 for row in rows), "Unexpected contamination")
        require(any(r["smoke"] for r in rows), "Warehouse smoke missed the sensor")
        signal = [r["signal"] for r in rows]
        require(not signal[0] and not signal[-1] and any(signal) == (fire_threshold < 7),
                "Missing warehouse control or unexpected high-threshold activation")
        return shaft

    def cycles(values):
        return not values[0] and any(values[1:12]) and not values[16] and any(values[17:28]) and not values[-1]

    require(cycles([r["signal"] for r in rows]), "Missing smoke transition")
    return shaft


def check_strokes(samples, circuit_rows, initial):
    """Reconstruct the shared wheel's fractional work from the street before each step."""
    require(circuit_rows[0]["credit"] == initial, "Fan credit changed before the first challenge")
    credit = initial
    for i in range(1, len(samples)):
        before = samples[i - 1]
        power = samples[i]["power"]
        if power and (before["near"] or before["downstream"]):
            # These single-grade plumes arrive at the first two cells.
            # With fewer than seven bands in the whole downstream span,
            # even its first cell has room. A blocked outlet would need
            # individual cell readings to establish whether work was due.
            require(before["near"] and before["downstream"] < 7, f"Cannot confirm an open fan stroke at sample {i}")
            credit = (credit + 2 * power) % 1000
        require(circuit_rows[i]["credit"] == credit, f"Wrong fan credit at sample {i}")
