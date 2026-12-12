"""Read the western catchment separately from the existing badwater in the east."""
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


def check_runoff(log, profile, start, first, middle, end):
    whole = profile == "whole"
    if any((start.smoke, start.ash(), start.soil, start.water_peak, first.ash(), first.soil, first.water_peak)):
        raise ValueError("Expected a clean start without ash, western soil or water pollution")
    if (first.smoke, first.tainted_smoke) != (5, 5 if profile else 0):
        raise ValueError("Unexpected first smoke")
    if middle.tick != start.tick + 58 or bool(middle.soil) != bool(profile) or bool(end.soil) != bool(profile):
        raise ValueError("Unexpected native soil response")
    if (middle.water_peak > .001) != whole or end.water_peak > .001:
        raise ValueError("Unexpected western water pulse")
    if not whole and (middle.water_peak or end.water_peak):
        raise ValueError("Unexpected contaminated water")
    if (end.ash(), end.tainted_ash) != {"": (65, 0), "roots": (67, 45), "whole": (82, 82)}[profile]:
        raise ValueError("Unexpected settled ash")
    washed = 25 if whole else 3
    receipts = re.findall(r"^BURN automatic_washout=registered .* prepared=(\d+) removed=(\d+) taint_volume=(\S+)$",
                          log, re.MULTILINE)
    if len(receipts) != 1:
        raise ValueError("Missing final washout receipt")
    prepared, removed, dose = receipts[0]
    if int(prepared) != washed or int(removed) != washed or not math.isclose(float(dose), washed*.02 if whole else 0, abs_tol=1e-6):
        raise ValueError("Unexpected native water dose")
    warnings = re.findall(r"^wildfire_timberborn_ash_runoff_warning cell_index=(\d+)$", log, re.MULTILINE)
    if len(warnings) != int(whole):
        raise ValueError("Expected one warning for actual pollution only")
    if whole and f"wildfire_timberborn_player_fire_alert_focus_ready cell_index={warnings[0]}" not in log:
        raise ValueError("Missing water focus")
    print(profile or "clean", "western water peak at 58", middle.water_peak, "final dose", dose,
          "final affected western soil columns", len(end.soil))
