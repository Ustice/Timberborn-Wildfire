"""Private settlement observations used by the four-pine trials."""
import base64
import json
from pathlib import Path
import struct
import zipfile

from runoff import western_soil, western_water

ROOT = 21023
OUTLET = ROOT + 1
POND = ROOT + 2
WALLS = {POND - 100, POND + 100, POND + 1}


def read_gate(data):
    structures = {}
    for entity in data["Entities"]:
        if entity["Template"] not in ("Levee.Folktails", "Floodgate.Folktails"):
            continue
        parts = entity["Components"]
        pos = parts["BlockObject"]["Coordinates"]
        i = pos["X"] + 100*pos["Y"] + 5000*pos["Z"]
        if i in WALLS or i == OUTLET:
            if i in structures or entity["Template"] != ("Floodgate.Folktails" if i == OUTLET else "Levee.Folktails"):
                raise ValueError("Unexpected waterworks")
            structures[i] = (entity["Id"], parts.get("Floodgate", {}).get("Height", 0))
    columns = data["Singletons"]["WaterMapNew"]["WaterColumns"]["Array"].split()

    def depth(i):
        if columns[i % 5000] == "0":
            return 0
        depth, _, _, floor, *_ = map(float, columns[i % 5000].split(":"))
        if floor != 4:
            raise ValueError("Unexpected gate floor")
        return depth

    return structures, depth(POND), depth(ROOT)


def read_sensor(data, gate, folder):
    sensors = [e for e in data["Entities"] if e["Template"] == "Wildfire.HeatSensor.Folktails"]
    if not sensors:
        return None
    sensor, = sensors
    parts = sensor["Components"]
    settings = parts["Wildfire.HeatSensor"]
    require(parts["BlockObject"]["Coordinates"] == {"X": 23, "Y": 8, "Z": 4}, "Unexpected sensor placement")
    current = (folder / "tree-layers").exists()
    expected = ("GreaterOrEqual", 6) if current else ("Greater", 4)
    require((settings["Mode"], settings["Threshold"]) == expected, "Unexpected sensor comparison")
    if current:
        require(settings["Scope"] == "Exposed", "Unexpected heat scope")
    outlet = next(e["Components"] for e in data["Entities"] if e["Id"] == gate[OUTLET][0])
    height = .85 if (folder / "gate").read_text() == "sensor-sill" else 0
    require(outlet["Floodgate"]["AutomationHeight"] == height, "Wrong gate automation height")
    reading = settings["Exposed" if current else "Reading"]
    return sensor["Id"], parts["Automator"]["State"], outlet.get("Automatable", {}).get("Input"), reading


COUNT = 165000


def require(ok, reason):
    if not ok:
        raise ValueError(reason)


class Snapshot:
    def __init__(self, file):
        with zipfile.ZipFile(file) as archive:
            data = json.loads(archive.read("world.json"))
        state = data["Singletons"]
        self.wind = state["WindService"]
        self.washout = state.get("WildfireAshWashout")
        clock = state["DayNightCycle"]
        self.native_tick = round(768 * (clock["DayNumber"] + clock["DayProgress"]))
        # Native DayNightCycle.Load multiplies the saved float by day length
        # and casts to int. The float can lie just below a whole day tick.
        fraction, = struct.unpack("<f", struct.pack("<f", clock["DayProgress"]))
        self.truncated_tick = 768 * clock["DayNumber"] + int(768 * fraction)
        self.phase = state["WildfireRuntime"].get("FirePhaseTicks")
        self.order = state.get("WildfirePlannedBurn", {}).get("Sites")
        lines = state["WildfireRuntime"]["Snapshot"].splitlines()
        require(lines[0] == "WF\t2" and lines[1].startswith("OWNED\t"), "Expected native material ownership")
        raw = base64.b64decode(lines[1].split("\t")[1], validate=True)
        envelope, version, w, h, d, self.tick, seed = struct.unpack_from("<7I", raw)
        require((envelope, version, w, h, d, seed) == (4, 1, 100, 50, 33, 0), "Unexpected field")
        require(struct.unpack_from("<I", raw, 100)[0] == COUNT and
                struct.unpack_from("<I", raw, 104 + 2 * COUNT)[0] == COUNT, "Invalid field dimensions")
        self.cells = struct.unpack_from(f"<{COUNT}H", raw, 104)
        self.transport = struct.unpack_from(f"<{COUNT}I", raw, 108 + 2 * COUNT)
        self.soil = dict(western_soil(state))
        self.water = dict(western_water(state))
        self.gate = read_gate(data)
        self.sensor = read_sensor(data, self.gate[0], Path(file).parent)
        self.circuit = [e for e in data["Entities"] if e["Template"].removesuffix(".Folktails") in
                        ("Wildfire.AirQualitySensor", "DepthSensor", "Relay", "Indicator", "Floodgate")]
        self.root_column = state["WaterMapNew"]["WaterColumns"]["Array"].split()[1023]
        self.water_peak = max(self.water.values(), default=0)
        self.smoke = sum((v >> 3) & 7 for v in self.transport)
        self.tainted_smoke = sum((v >> 3) & 7 for v in self.transport if v & 0x1c0)
        self.tainted_ash = sum((v >> 9) & 7 for v in self.transport if v & 0x7000)
        self.burning = {i for i, cell in enumerate(self.cells) if cell >> 13}
        self.plants = {}
        self.trees = {}
        self.growth = {}
        layered = (Path(file).parent / "tree-layers").exists()
        self.dead = set()
        self.flood_stress = {}
        self.bells = []
        for e in data["Entities"]:
            if e["Template"] == "Wildfire.FireBell.Folktails":
                self.bells.append(e["Components"].get("PausableBuilding", {}).get("Paused", False))
            if e["Template"] not in ("Birch", "Oak", "Pine", "BlueberryBush"):
                continue
            parts = e["Components"]
            pos = parts["BlockObject"]["Coordinates"]
            i = pos["X"] + 100 * pos["Y"] + 5000 * pos["Z"]
            self.plants[i] = e["Template"]
            if layered:
                self.growth[i] = parts.get("Growable", {}).get("GrowthProgress", 1)
            if e["Template"] != "Pine":
                continue
            flood = parts.get("LivingWaterNaturalResource", {})
            if flood.get("DeathByFlooding"):
                self.flood_stress[i] = flood.get("DyingProgress", 0)
            self.trees[i] = e["Id"].replace("-", "")
            if parts.get("LivingNaturalResource", {}).get("IsDead"):
                self.dead.add(i)

    def fuel(self, base):
        return tuple(self.cells[base + 5000 * height] & 15 for height in range(3))

    def wood(self, grove):
        return sum(sum(self.fuel(tree)) for tree in grove)

    def ash(self):
        return sum((v >> 9) & 7 for v in self.transport)


def steady_clock(queued, current):
    # Stock native tick = 0.6 s. This fixture starts without a saved phase
    # and advances two native ticks to prepare its first fire step.
    elapsed = current.native_tick - queued.native_tick
    steps, phase = divmod(2_000_000 + 6_000_000 * elapsed, 10_000_000)
    require(queued.phase == 2_000_000 and current.phase == phase and current.tick == queued.tick + steps,
            "Fire interval drifted against the native day clock")
