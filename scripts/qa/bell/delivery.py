"""Compare the tank-free pine delivery with a restart after pickup."""
import csv
import struct


def check_alarm(folder, log):
    with (folder / "probe/Localizations/enUS.csv").open() as file:
        messages = {row[0]: row[1] for row in csv.reader(file) if len(row) >= 2}
    sent = [line for line in log.splitlines() if line.startswith("wildfire_timberborn_player_fire_alert_updated ")
            and " notification_sent=true " in line]
    if (len(sent) != 1 or " tick=1 " not in sent[0] or " focus_cell_index=21023 " not in sent[0]
            or f'message="{messages["Wildfire.FireAlert.Keeper"]}"' not in sent[0]
            or "wildfire_timberborn_player_fire_alert_focus_ready cell_index=21023" not in log):
        raise ValueError("Missing staffed Fire Bell warning at the burning pine")


def new_birches(before, grown, other):
    # In this fixture a newly sprouted birch occupies just its base cell.
    # Only count a new native identity outside the incident, unique to one run.
    for key in grown.keys() - before.keys() - other.keys():
        entity = grown[key]
        if entity["Template"] != "Birch":
            continue
        parts = entity["Components"]
        if parts.get("LivingNaturalResource", {}).get("IsDead"):
            continue
        if not 0 <= parts.get("Growable", {}).get("GrowthProgress", 1) < .05:
            continue
        pos = parts["BlockObject"]["Coordinates"]
        x, y, z = pos["X"], pos["Y"], pos["Z"]
        if max(abs(x - 23), abs(y - 10)) > 16:
            yield x + 100 * y + 5000 * z


def check_growth(before, left, right):
    # Compare a cold, empty site with precisely the native fuel, presence and
    # flammability bits of a new birch. Heat, flame and water must stay zero.
    def cells(pair):
        return struct.unpack(f"<{len(pair[1]) // 2}H", pair[1])

    original = cells(before)
    a, b = cells(left), cells(right)
    births = set(new_birches(before[0], left[0], right[0]))
    sprouts = set(new_birches(before[0], right[0], left[0]))
    for index, (first, second) in enumerate(zip(a, b, strict=True)):
        if first == second:
            continue
        if original[index] != 0 or not (
                (index in births and first == 0x1102 and second == 0) or
                (index in sprouts and first == 0 and second == 0x1102)):
            raise ValueError(f"Unexplained delivery field change at cell {index}")
        print("New distant birch in", "control" if first else "restart", "at", index)
