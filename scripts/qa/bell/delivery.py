"""Check the initial alarm and explain native saplings in tank-free replays."""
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


def new_saplings(before, grown, other, species):
    # Only a new native identity outside the incident, unique to one run.
    for key in grown.keys() - before.keys() - other.keys():
        entity = grown[key]
        tree = entity["Template"]
        if tree not in species:
            continue
        parts = entity["Components"]
        if parts.get("LivingNaturalResource", {}).get("IsDead"):
            continue
        if not 0 <= parts.get("Growable", {}).get("GrowthProgress", 1) < .05:
            continue
        pos = parts["BlockObject"]["Coordinates"]
        x, y, z = pos["X"], pos["Y"], pos["Z"]
        if max(abs(x - 23), abs(y - 10)) > 16:
            yield x + 100 * y + 5000 * z, tree


def check_growth(before, left, right, *, incoming=False):
    # A sapling adds only fuel, presence and flammability. In the receiving
    # bell review the site may already be damp. Its water must never change.
    species = {"Birch": 0x1102}
    if incoming:
        species["Pine"] = 0x1308
    sites = (0, 0x0400) if incoming else (0,)

    def cells(pair):
        return struct.unpack(f"<{len(pair[1]) // 2}H", pair[1])

    original = cells(before)
    a, b = cells(left), cells(right)
    births = dict(new_saplings(before[0], left[0], right[0], species))
    sprouts = dict(new_saplings(before[0], right[0], left[0], species))
    for index, (first, second) in enumerate(zip(a, b, strict=True)):
        if first == second:
            continue
        base = original[index]
        tree = births.get(index) or sprouts.get(index)
        if base not in sites or not tree or (index in births and index in sprouts):
            raise ValueError(f"Unexplained fire field change at cell {index}")
        grown = base | species[tree]
        expected = (grown, base) if index in births else (base, grown)
        if (first, second) != expected:
            raise ValueError(f"Unexplained fire field change at cell {index}")
        print("New distant", tree, "in", "control" if index in births else "restart", "at", index)
