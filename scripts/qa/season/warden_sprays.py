"""Match Warden receipts to committed fire steps, independently of the station panel."""
import re

from check import observed_steps, require


def receipts(log):
    return re.findall(r'^wildfire_warden beaver=(\S+) phase=(Returning|Retargeting) cell=(\d+) status="(Foam|Water) applied"$', log, re.M)


def trip_ticks(folder, log):
    if not (folder / "player-package.json").exists():
        return committed_ticks(log)
    return committed_ticks(log, player_steps={tick for _, tick in observed_steps(folder, log)})


def committed_ticks(log, *, player_steps=None):
    # Retargeting can finish in the very same rendered frame. Use the
    # completed dispatch containing the commitment, independent of panel updates.
    ticks = []
    pending = False
    previous = None
    for line in log.splitlines():
        if line.startswith("wildfire_warden beaver=") and line.endswith(' applied"'):
            require(not pending, "Two commitments in one Warden step")
            pending = True
        # Packaged builds omit per-step logging. Only attribute a receipt
        # between two adjacent field samples on the audited player clock.
        if player_steps is not None and line.startswith("INCIDENT tick="):
            current = int(line.split()[1].split("=")[1])
            if pending:
                require(previous == current - 1 and current in player_steps, "Unconfirmed player discharge")
                ticks.append(current)
                pending = False
            previous = current
        if pending and player_steps is None and line.startswith("wildfire_timberborn_runtime_dispatched "):
            ticks.append(int(re.search(r" tick=(\d+) ", line)[1]))
            pending = False
    require(not pending, "Orphaned discharge")
    return ticks


def water_targets(log, ticks):
    sites = [int(cell) for _, phase, cell, kind in receipts(log) if phase == "Returning" and kind == "Water"]
    require(len(ticks) == len(sites), "Missing or unexpected water receipt")
    check_panel_count(log, len(ticks))
    return sites


def check_panel_count(log, count):
    # The station can update a frame late or change its label during a
    # single walk home. Check the number of visits separately from timing.
    reported = 0
    applied = False
    for reason in re.findall(r"^WARDEN tick=\d+ .*? reason=(\S+) ", log, re.M):
        if reason == "Applied" and not applied:
            reported += 1
        applied = reason == "Applied"
    require(reported == count, "Station panel disagrees with spray count")


def verify_impacts(folder, log, ticks, sites):
    from delivery import apply_frame
    require(len(ticks) == len(sites) > 0, "Unmatched discharge")
    previous = None
    steps = dict(zip(ticks, sites))
    require(len(steps) == len(sites), "Unobserved discharge")
    cells = [0] * (128*128*33)
    with (folder / "fire-cells.bin").open("rb") as trace:
        for t in map(int, re.findall(r"^INCIDENT tick=(\d+) ", log, re.M)):
            if t in steps:
                require(previous == t - 1, "Missing pre-spray frame")
                require(0 <= steps[t] < len(cells) and cells[steps[t]] >> 13, "No flame before spray")
                require(cells[steps[t]] & 15, "Spent target before spray")
            apply_frame(trace, cells, t)
            previous = t
            if t in steps:
                cell = cells[steps.pop(t)]
                require(not cell >> 13 and (cell >> 10 & 3), "No wet impact")
        require(not trace.read(1), "Unreported cell trace data")
    require(not steps, "Missing spray frame")
