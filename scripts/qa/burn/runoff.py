"""Read the western catchment separately from the existing badwater in the east."""
import hashlib
import math
import re


def western_water(state):
    columns = state["WaterMapNew"]["WaterColumns"]["Array"].split()
    if len(columns) != 10000:
        raise ValueError("Unexpected water column layout")
    for i, column in enumerate(columns):
        if i % 100 >= 40 or column == "0":
            continue
        depth, concentration, overflow, *_ = map(float, column.split(":"))
        if not 0 <= concentration <= 1:
            raise ValueError("Invalid native water concentration")
        if depth + overflow > 0:
            yield i, concentration


def western_soil(state):
    levels = state["SoilContaminationSimulator"]["ContaminationLevels"]["Array"].split()
    if len(levels) != 10000:
        raise ValueError("Unexpected soil layout")
    for i, level in enumerate(levels):
        if i % 100 < 40 and float(level) > 0:
            yield i, float(level)


# Dec 12 and 13 archived burns used the previous, faster heat release.
FAST_HEAT = "3c3c086a09cf3e1c06ebe8c3495d360a1830ebd8cb322f9105f81c05da0e2802"


def check_runoff(folder, log, profile, start, first, middle, end):
    shader = folder / "probe/ComputeShaders/wildfire_compute_mac"
    legacy = hashlib.sha256(shader.read_bytes()).hexdigest() == FAST_HEAT
    whole = profile == "whole"
    if any((start.smoke, start.ash(), start.soil, start.water_peak, first.ash(), first.soil, first.water_peak)):
        raise ValueError("Expected a clean start without ash, western soil or water pollution")
    heat = first.cells[21023] >> 4 & 15
    # At ticks 1889 and 1893 the dry pine rolls 8 and 9 against pressure 8.
    # Neither earns the bonus heat that the immediate spark got at tick 1888.
    delayed = start.order.endswith(("/smoke", "/5"))
    if heat != (13 if legacy else 2 if delayed else 3):
        raise ValueError("Unexpected heat release at pine base")
    smoke = min(5, 1 + heat // 3)
    if (first.smoke, first.tainted_smoke) != (smoke, smoke if profile else 0):
        raise ValueError("Unexpected first smoke")
    if middle.tick != start.tick + 58 or bool(middle.soil) != bool(profile) or bool(end.soil) != bool(profile):
        raise ValueError("Unexpected native soil response")
    # The smaller plume lands short of the river. A separate late
    # release brings water to the ash to exercise actual pollution.
    if not legacy:
        dry = not (folder / "release").exists()
        if dry and start.order.endswith("/5") and profile in ("", "whole"):
            # The synthetic crown grades fall to zero between steps 25 and 45.
            # Check the tainted portion separately from the total plume.
            plume = (85, 63, 49 if whole else 0)
            settled = (8, 67, 63 if whole else 0)
            if (middle.tainted_smoke, end.tainted_smoke) != (16 if whole else 0, 0):
                raise ValueError("Unexpected contaminated smoke during the five-step burn")
        elif dry and not profile and start.order.endswith("/smoke"):
            plume, settled = (66, 67, 0), (0, 64, 0)
        elif (folder / "tree-layers").exists():
            # One pine is at 21% growth. With two fewer upper layers,
            # the last isolated flame burns longer and leaves smoke at 120.
            tainted = {"": 0, "roots": 23, "whole": 43}[profile]
            plume = (52, 43, tainted)
            settled = (3, 43, tainted)
            if not dry:
                settled = (0, 41, 41 if whole else 0)
        else:
            plume = (84, 52, {"": 0, "roots": 25, "whole": 52}[profile])
            settled = (0, 45, {"": 0, "roots": 25, "whole": 45}[profile])
        if (middle.smoke, middle.ash(), middle.tainted_ash) != plume:
            raise ValueError("Unexpected fallout while the crowns are burning")
        if (end.smoke, end.ash(), end.tainted_ash) != settled:
            raise ValueError("Unexpected residual smoke or settled ash")
        if middle.water_peak or end.water_peak:
            raise ValueError("Unexpected pollution before water reaches the grove")
        if dry:
            check_receipt(log, 0, 0)
        return
    if (middle.water_peak > .001) != whole or end.water_peak > .001:
        raise ValueError("Unexpected western water pulse")
    if not whole and (middle.water_peak or end.water_peak):
        raise ValueError("Unexpected contaminated water")
    if (end.ash(), end.tainted_ash) != {"": (65, 0), "roots": (67, 45), "whole": (82, 82)}[profile]:
        raise ValueError("Unexpected settled ash")
    washed = 25 if whole else 3
    check_receipt(log, washed, washed if whole else 0)


def check_rinse(log, profile, before, samples, release=100):
    if before.root_column != "0" or before.washout or before.burning:
        raise ValueError("Expected dry ash after the flames died")
    if not re.search(rf"^BURN water step={release} automatic_washout=registered .* prepared=0 removed=0 taint_volume=0$", log, re.M):
        raise ValueError("Washout before the release")
    polluted = profile == "whole"
    ash = before.ash()
    for sample in samples:
        remaining = sample.ash()
        if not 0 < remaining < ash or sample.smoke or sample.burning:
            raise ValueError("Expected progressive washout without combustion")
        if sample.tainted_ash != (remaining if polluted else 0) or (sample.water_peak > 0) != polluted:
            raise ValueError("Water contamination inconsistent with the ash source")
        if not sample.washout or sample.washout.get("LastCell", -1) < 0:
            raise ValueError("Missing saved ash cursor")
        if sample.washout.get("LastDoseTick") != (sample.tick if polluted else None):
            raise ValueError("Missing saved washout progress")
        ash = remaining
    removed = before.ash() - ash
    check_receipt(log, removed, removed if polluted else 0, shallow=True)


def check_receipt(log, washed, contaminated, *, shallow=False):
    receipts = re.findall(r"^BURN automatic_washout=registered .* prepared=(\d+) removed=(\d+) taint_volume=(\S+)$",
                          log, re.MULTILINE)
    if len(receipts) != 1:
        raise ValueError("Missing final washout receipt")
    prepared, removed, dose = receipts[0]
    # One wet cell per step, up to three ash units per cell. Shallow
    # columns can saturate before taking the nominal .02 per unit.
    if int(removed) != washed or not int(prepared) <= washed <= 3 * int(prepared):
        raise ValueError("Washout count disagrees with the field")
    expected = contaminated * .02
    if shallow and contaminated:
        if not 0 < float(dose) <= expected + 1e-6:
            raise ValueError("Invalid saturated water dose")
    elif (not shallow and int(prepared) != washed) or not math.isclose(float(dose), expected, abs_tol=1e-6):
        raise ValueError("Unexpected native water dose")
    warnings = re.findall(r"^wildfire_timberborn_ash_runoff_warning cell_index=(\d+)$", log, re.MULTILINE)
    if len(warnings) != int(contaminated > 0):
        raise ValueError("Expected one warning for actual pollution only")
    if contaminated and f"wildfire_timberborn_player_fire_alert_focus_ready cell_index={warnings[0]}" not in log.splitlines():
        raise ValueError("Missing water focus")
    print("Ash washed away", washed, "contaminated", contaminated, "dose", dose)
