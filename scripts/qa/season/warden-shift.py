"""Review the same in-range oak before and after a Warden's shift."""
import csv
from dataclasses import dataclass
import json
from pathlib import Path
import re
import sys
import zipfile

from check import Reading, check_archive, digest, observed_steps, require
from cooling import check_elapsed, decode, projection, summarize
from waterfalls import supply
from warden_hours import check_reopened, require_spray_difference


def world(path):
    with zipfile.ZipFile(path) as archive:
        return json.loads(archive.read("world.json"))


def crew(data, water=5):
    entities = data["Entities"]
    station, = [e for e in entities if e["Template"] == "Wildfire.WardenStation.IronTeeth"]
    worker, = [e for e in entities if e["Components"].get("Worker", {}).get("Workplace") == station["Id"]]
    # Empty native inventories can be absent from the save. The station
    # itself must still exist and the observed pack and store must agree.
    require("Wildfire.WardenStation" in station["Components"] and supply(station) == water,
            "Unexpected station water")
    return station["Id"], worker["Id"]


def opening_label(loc, saved, assignment):
    # Before unpausing, the worker can be assigned and still across town.
    station, worker = assignment
    actor, = [e["Components"] for e in saved["Entities"] if e["Id"] == worker]
    if actor.get("Enterer", {}).get("CurrentBuilding") != station and "Wildfire.Warden.Away" in loc:
        return "Wildfire.Warden.Away"
    return "Wildfire.Warden.Ready"


def check_break(save, review, loc):
    # Flood from this oak's base in the saved field, independent of the
    # native tool picker. Its occupied canopy connects to its own trunk.
    def fuel(x, y, z):
        if not (0 <= x < 128 and 0 <= y < 128 and 0 <= z < len(save.cells)//16384):
            return False
        cell = save.cells[x + 128*(y + 128*z)]
        return cell & 0x1000 and cell & 15

    def square(x, y, z, radius):
        for a in range(x-radius, x+radius+1):
            for b in range(y-radius, y+radius+1):
                if fuel(a, b, z):
                    yield a, b, z

    linked = set()
    pending = {(65, 56, 16)}
    while pending:
        x, y, z = pending.pop()
        linked.add((x, y, z))
        pending.update(square(x, y, z, 1))
        pending.update((x, y, h) for h in (z-1, z+1) if fuel(x, y, h))
        pending.difference_update(linked)
    columns = {(x, y) for x, y, _ in linked}
    across = {(a, b) for point in linked for a, b, _ in square(*point, 2)} - columns
    require(1 < len(columns) <= 100 and across, "Expected a linked stand with a narrow gap")
    lines = review.split(" | ")
    require(loc["Wildfire.Burn.Connected"].format(len(columns)-1) in lines and
            loc["Wildfire.Burn.Gap"].format(len(across)) in lines, "Wrong linked or exposed tile count")
    print("Other linked tiles", len(columns)-1, "across a narrow gap", len(across))


def check_spray(log, saved, end, age):
    # Water can be restocked before the final save. Check the actual
    # transfer into the worker's pack, discharge and any later delivery.
    changes = re.findall(r"^SHIFT_WATER age=(\d+) stock=(\d+) loaded=(\w+)$", log, re.M)
    times = [int(t) for t, _, _ in changes]
    states = [(int(count), loaded) for _, count, loaded in changes]
    start = sum(map(supply, saved["Entities"]))
    expected = [(5, "False"), (4, "True"), (4, "False")]
    if start == 0:
        expected.insert(0, (0, "False"))
        require('status="Waiting for water"' in log, "No observed wait for the first delivery")
    require(states in (expected, [*expected, (5, "False")]), "Unexpected Warden water transfers")
    shot = len(expected)-1
    require(times == sorted(times) and times[0] == 0 and times[shot] == age,
            "Water was not discharged as the oak went out")
    require(start == states[0][0] and sum(map(supply, world(end.path)["Entities"])) == states[-1][0],
            "Station and packs disagree with recorded water")
    print("Supply ready at", times[shot-2], "loaded at", times[shot-1], "sprayed at", age,
          "refill", times[-1] if len(states) > len(expected) else "none")
    return times[shot-2]


def check_missed_call(log, phases, sprays, assignment, end, root):
    require(len(phases) >= 2 and phases[1][1:] == ("False", "Idle") and all(phase == "Idle" for _, _, phase in phases) and not sprays and
            f'cell={root} status="Waiting for water"' in log, "Expected a Warden waiting until shift end")
    changes = re.findall(r"^SHIFT_WATER age=(\d+) stock=(\d+) loaded=(\w+)$", log, re.M)
    require(len(changes) == 2 and changes[0] == ("0", "0", "False") and changes[1][1:] == ("5", "False") and
            int(changes[1][0]) > int(phases[1][0]), "Expected delivery after the shift with no pack transfer")
    data = world(end.path)
    require(crew(data) == assignment and sum(map(supply, data["Entities"])) == 5 and end.cells[root] >> 13,
            "Expected five unused water and a burning oak")
    print("Off duty at", phases[1][0], "delivery at", changes[1][0], "no spray")
    return int(changes[1][0])


def check_restart(parent, log, steps, end):
    check_archive(parent)
    original = decode((parent/"cooling.bin").read_bytes())
    require(all(original.get(tick) == row for tick, row in steps.items()), "Active field changed after restart")
    finish = Reading(parent/"after-fire.timber", 128)
    require((end.tick, end.time, end.phase, end.cells, end.air) ==
            (finish.tick, finish.time, finish.phase, finish.cells, finish.air), "Different final field or clock")
    events = r"^SHIFT_WATER .+$"
    require(re.findall(events, log, re.M) == re.findall(events, (parent/"game.log").read_text(), re.M),
            "Different water transfers after restart")
    print("Restart matched the uninterrupted water transfers and", len(steps), "active field records")


def check_closure(folder, log, loc, before):
    opening = Reading(folder/"opening.timber", 128)
    end = Reading(folder/"after-closure.timber", 128)
    check_elapsed(opening, end, observed_steps(folder, log))
    saved = world(opening.path)
    assignment = crew(saved)
    require(assignment == crew(world(end.path)), "Changed Warden, station or water")
    steps = decode((folder/"cooling.bin").read_bytes())
    require(end.tick - opening.tick >= 20 and list(steps) == list(range(opening.tick+1, end.tick+1))
            and steps[end.tick] == projection(end), "Missing field steps or final save mismatch")
    footprint = [x + 128*y + 16384*z for x in range(65, 68) for y in range(65, 68) for z in range(16, 19)]
    hot = {tick-opening.tick for tick, row in steps.items()
           if any((row.get(i, (0,))[0] >> 4 & 15) >= 5 for i in footprint)}
    require(hot and max(hot) < end.tick-opening.tick, "Station never heated or never cooled")
    rows = re.findall(r"^SHIFT_STABLE age=(\d+) open=(\w+) paused=False hot=(\w+) damaged=False "
                      r"operational=(\w+) staff=(\d+) status=(.+)$", log, re.M)
    require(len(rows) == log.count("SHIFT_STABLE ") and rows and rows[0][0] == "0" and
            rows[0][-1] == loc[opening_label(loc, saved, assignment)], "Unexpected initial station status")
    seen = returned = False
    for age, unblocked, danger, operational, staff, label in rows:
        closed = int(age) in hot
        require(unblocked == str(not closed) and danger == str(closed), "Blocker disagrees with heat")
        require(operational == str(before or not closed), "Unexpected station availability")
        if closed:
            expected = "NoWorker" if before else "Hot"
            require(staff == "0" and label == loc["Wildfire.Warden." + expected], "Wrong closure explanation")
            seen = True
        elif int(age) > max(hot):
            require(label != loc.get("Wildfire.Warden.Hot"), "Stale closure after cooling")
            if staff == "1" and label == loc["Wildfire.Warden.NoFire"]:
                returned = True
    require(seen and returned, "Missing stable closure or return to watch")
    print("Station closed at", sorted(hot), "and resumed watch with the same Warden and five water")


@dataclass(frozen=True)
class Response:
    start: int
    conditions: tuple
    steps: dict
    closing: int | None
    spray: int | None
    water_ready_age: int | None


def audit(folder, source):
    check_archive(folder)
    require(digest(source) == digest(folder/"copy"/(folder.name+".timber")), "Source changed")
    trial = (folder/"warden-shift").read_text()
    log = (folder/"game.log").read_text()
    require(not re.search(r"SEASON failed|Exception:|Shader error|^wildfire_\w+_failed ", log, re.M), "Native error")
    with (folder/"probe"/"Localizations"/"enUS.csv").open() as file:
        loc = {r[0]: r[1] for r in csv.reader(file) if len(r) >= 2}
    if trial in ("closure-before", "closure"):
        check_closure(folder, log, loc, trial == "closure-before")
        return
    reopen = trial == "late-reopen"
    extra = reopen or trial == "late-extra"
    late = extra or trial in ("late", "late-empty")
    shortage = extra or trial in ("empty", "late-empty")
    idle = trial == "idle"
    mode = "standby" if late or idle else trial
    waited = 0
    if idle:
        transitions = re.findall(r"^SHIFT_RENDER (sleeping=[1-9]\d*|flames=[1-9]\d*)$", log, re.M)
        require(len(transitions) == 2 and transitions[0].startswith("sleeping=") and transitions[1].startswith("flames="),
                "Missing idle renderer or live flame draw")
        waited = int(transitions[0].split("=")[1])
        print("Renderer", *transitions)
    delayed = mode in ("standby", "resume")
    daytime = mode in ("day", "empty") or delayed
    require(daytime or mode in ("watch", "night"), "Unknown trial")
    opening = Reading(folder/"opening.timber", 128)
    clock = (479, 809) if mode == "resume" else (459, 797)
    require(opening.day == 216 and (opening.time % 768, opening.tick) == clock, "Unexpected opening")
    saved = world(opening.path)
    assignment = crew(saved)
    rows = re.findall(r"^SHIFT hours=(\w+) status=(.+?) review=(.*)$", log, re.M)
    require([r[0] for r in rows] == (["True"] if daytime else ["True", "False"]), "Missing shift evidence")
    for hours, status, review in rows:
        night = hours == "False"
        on_duty = "Wildfire.Warden.NoFire" if mode == "standby" else opening_label(loc, saved, assignment)
        if shortage:
            on_duty = "Wildfire.Warden.NoWater"
        require(status == loc["Wildfire.Warden.OffDuty" if night else on_duty], "Wrong duty")
        if "Wildfire.Burn.NoWater" in loc:
            require((loc["Wildfire.Burn.NoWater"].format(1) in review) == shortage,
                    "Wrong water warning at the reviewed oak")
        if "Wildfire.Burn.WardenAway" in loc:
            away = not night and on_duty == "Wildfire.Warden.Away"
            require((loc["Wildfire.Burn.WardenAway"].format(1, 1) in review) == away,
                    "Burn review disagrees with the Warden's access to stored water")
        # Archived builds used the same message for a vacant post and the end of a shift.
        off_duty = loc.get("Wildfire.Burn.OffDuty", loc["Wildfire.Burn.Unstaffed"])
        require(loc["Wildfire.Burn.Sites"].format(1, 0) in review and
                (off_duty.format(1) in review) == night, "Wrong staffed coverage")
        if "Wildfire.Burn.OffDuty" in loc:
            require(loc["Wildfire.Burn.Unstaffed"].format(1) not in review, "Assigned Warden reported vacant")

    before = opening
    if late:
        before = Reading(folder/"late-watch.timber", 128)
        saved = world(before.path)
        require(before.tick == opening.tick + 26 and before.time % 768 == 502 and assignment == crew(saved),
                "Different late watch or worker")
        require(sum(map(supply, saved["Entities"])) == 5, "Expected all water in station")
    if shortage:
        stocked = before
        before = Reading(folder/"empty-station.timber", 128)
        saved = world(before.path)
        require(crew(saved, water=0) == assignment and sum(map(supply, saved["Entities"])) == 0,
                "A crew or pack changed while preparing the shortage")
        require((before.tick, before.time, before.phase, before.seed, before.cells, before.air) ==
                (stocked.tick, stocked.time, stocked.phase, stocked.seed, stocked.cells, stocked.air), "Shortage changed the field")
    elif delayed and not idle and not late:
        if mode == "standby":
            before = Reading(folder/"before-alarm.timber", 128)
        saved = world(before.path)
        require(before.tick == 809 and assignment == crew(saved), "Different watch or alarm time")
        actor, = [e["Components"] for e in saved["Entities"] if e["Id"] == assignment[1]]
        duty = actor["BehaviorManager"]
        if mode == "resume":
            prior = Reading(source, 128)
            require(crew(world(source)) == assignment and duty["RunningBehavior"] ==
                    assignment[0]+":WaitInsideIdlyWorkplaceBehavior" and duty["RunningExecutorId"] == "WaitExecutor",
                    "The Warden did not resume the station watch")
            require((prior.cells, prior.air, prior.phase, prior.seed) ==
                    (opening.cells, opening.air, opening.phase, opening.seed), "Reload changed the field")
        print("Before alarm", duty["RunningBehavior"].split(":")[-1], duty["RunningExecutorId"],
              actor["Character"]["Position"])
    elif not daytime:
        before = Reading(folder/"after-shift.timber", 128)
        require(512 <= before.time % 768 <= 515 and assignment == crew(world(before.path)), "Different shift or staff")
    if "Wildfire.Burn.Gap" in loc:
        check_break(before if daytime else opening, rows[0][2], loc)
        if not daytime:
            check_break(before, rows[1][2], loc)
    end = Reading(folder/("after-cancel.timber" if mode == "watch" else "after-fire.timber"), 128)
    observed = observed_steps(folder, log)
    check_elapsed(opening, end, observed)
    if "Wildfire.Burn.ShiftEnding" in loc:
        # 32 ticks per hour. The shift in this save ends at hour 16.
        warning = loc["Wildfire.Burn.ShiftEnding"]
        when = before.time if daytime else opening.time
        if idle:
            when += observed[waited-1][0]
        require((warning in rows[0][2]) == (480 <= when % 768 < 512) and
                (daytime or warning not in rows[1][2]), "Wrong shift warning")
    steps = decode((folder/"cooling.bin").read_bytes())
    require(list(steps) == list(range(opening.tick+1, end.tick+1)) and steps[end.tick] == projection(end),
            "Missing observations or disagreement with final save")
    if mode == "watch":
        a, b = world(before.path), world(end.path)
        require(a["Entities"] == b["Entities"] and all(a["Singletons"][key] == b["Singletons"][key]
                for key in ("DayNightCycle", "WildfireRuntime")), "Cancelling the review changed the world")
        print("Same Warden and five water. Coverage warning changed at shift end. Cancel preserved the world.")
        return

    alarm = before.tick + waited
    if late:
        require(steps[alarm] == projection(before), "Observation missed the moment before confirmation")
    if idle:
        # The recorder includes landed ash. Its amount can decline during
        # ordinary work even while fire, smoke and contamination stay fixed.
        prior = projection(before)
        for tick in range(before.tick+1, alarm+1):
            current = steps[tick]
            require(current.keys() == prior.keys(), "Active footprint changed before the idle alarm")
            for index, (cell, air) in current.items():
                old_cell, old_air = prior[index]
                require(cell == old_cell and not cell & 0xe0f0 and not air & 0x1ff and
                        (air ^ old_air) & ~0x600 == 0 and air <= old_air,
                        "Unexpected heat, plume or deposit change before the idle alarm")
            prior = current

    # Validate the chosen oak independently of the panel or executor log.
    root = 65 + 128*(56 + 128*16)
    require(before.cells[root] == 0x110f and steps[alarm+1][root][0] >> 13, "Expected the dry oak to catch")
    # Older player kits only showed the generic fire message.
    if "Wildfire.FireAlert.Warden" in loc:
        after_hours = "Wildfire.FireAlert.WardenOffDuty"
        key = "Wildfire.FireAlert.Warden" if daytime else (
            after_hours if after_hours in loc else "Wildfire.FireAlert.Unstaffed")
        if shortage:
            key = "Wildfire.FireAlert.NoWater"
        warning = [line for line in log.splitlines() if line.startswith("wildfire_timberborn_player_fire_alert_updated ")
                   and f" tick={alarm+1} " in line and " notification_sent=true " in line]
        require(len(warning) == 1 and f" focus_cell_index={root} " in warning[0] and
                f'message="{loc[key]}"' in warning[0], "Wrong watch or location in the ignition warning")
        if "SHIFT_NOTICE " in log:
            require(re.findall(r"^SHIFT_NOTICE picking=Position text=(.+)$", log, re.M) == [loc[key]],
                    "The visible warning was replaced or not clickable")
            require(re.findall(r"^SHIFT_CUTAWAY action=(\w+) top=16 target=\(65\.50, 16\.00, 56\.50\)$", log, re.M)
                    == ["warning", "station"] and "SHIFT_REVEALED " in log and (folder/"revealed.png").is_file(),
                    "The warning or station left the burning oak hidden")
    phases = re.findall(r"^SHIFT_RUN age=(\d+) hours=(\w+) phase=(\w+)$", log, re.M)
    sprays = re.findall(r'^wildfire_warden .* phase=Returning cell=(\d+) status="Water applied"$', log, re.M)
    missed = trial == "late-empty" or (reopen and not sprays)
    if "Wildfire.ShowFire.One" in loc:
        focus = re.findall(r"^SHIFT_FOCUS age=(\d+) target=\(([^)]+)\) label=(.+)$", log, re.M)
        require(len(focus) == 1, "Missing live fire button")
        age, position, label = focus[0]
        point = tuple(float(axis) for axis in position.split(","))
        require(label == loc["Wildfire.ShowFire.One"] and point == (65.5, 16, 56.5) and
                steps[alarm+int(age)][root][0] >> 13, "Fire button missed the burning oak")
        require(re.findall(r"^SHIFT_END visible=(\w+)$", log, re.M) == [str(mode == "night" or missed)],
                "Unexpected visibility after response")
    changes = re.findall(r"^SHIFT_EXTEND (.*)$", log, re.M)
    change_age = 12 if reopen else 3
    require(changes == ([f"age={change_age} hours=17"] if extra else []), "Unexpected workday change")
    closing = next((int(age) for age, h, _ in phases if h == "False"), None)
    if extra or missed:
        def workday(data):
            return data["Singletons"]["WorkingHoursManager"]["WorkedPartOfDay"] * 24
        require(abs(workday(saved) - 16) < .001 and abs(workday(world(end.path)) - (17 if extra else 16)) < .001,
                "Unexpected workday in late shortage saves")
    if reopen:
        closing = check_reopened(log, phases)
        require(steps[alarm+12][root][0] >> 13, "Fire was already out at the schedule change")
    elif extra:
        require(closing in (25, 26), "Warden did not finish one hour later")
    elif late:
        require(phases and phases[0] == ("0", "True", "Idle") and
                closing == 6,
                "Expected a call six steps before closing")
        if not missed:
            require(("6", "False", "Approaching") in phases and ("9", "False", "Returning") in phases,
                    "Expected a Warden to finish the trip after hours")
    ready = None
    if missed:
        require(reopen or len(phases) == 2, "Unexpected activity after closing")
        ready = check_missed_call(log, phases, sprays, assignment, end, root)
    elif not daytime:
        require(phases == [("0", "False", "Idle")] and not sprays, "Unexpected overnight dispatch")
    else:
        launch = ("AwaitingApplication",) if mode == "day" else ("Fetching", "Approaching")
        require(phases and phases[0] == ("0", "True", "Idle") and
                any(hours == "True" and phase in launch for _, hours, phase in phases) and
                sprays == [str(root)], "Expected one daytime response and one paid spray on the reviewed oak")
    if (folder/"warden-tank").exists():
        current = "Wildfire.Warden.TankWater" in loc
        samples = re.findall(r"^SHIFT_TANK phase=(\w+) loaded=(\w+) cargo=(.*?) duty=(.*)$", log, re.M)
        expected = []
        for phase, key in [("Approaching", "TankWater"), ("Returning", "TankEmpty"), ("Idle", None)]:
            visible = current and key is not None
            expected.append((phase, str(phase == "Approaching"), "hidden" if visible else "Carrying: nothing",
                             loc["Wildfire.Warden." + key] if visible else "hidden"))
            require((folder/f"tank-{phase}.png").stat().st_size > 0, "Missing selected Warden")
        require(samples == expected, "Warden tank display differs from the paid water trip")
        print("Selected Warden tank display", "verified" if current else "absent in earlier package")
    extinguished = None
    # Day trials predating the water warning did not record pack transfers.
    if not missed and (delayed or mode == "empty" or (mode == "day" and "Wildfire.Burn.NoWater" in loc)):
        extinguished = next((tick for tick, row in steps.items()
                             if tick > alarm and not row.get(root, (0, 0))[0] >> 13), None)
        require(extinguished is not None, "Reviewed oak never went out")
        ready = check_spray(log, saved, end, extinguished-alarm)
        if mode == "resume" and digest(folder/"player-package.json") == digest(source.parent/"player-package.json"):
            check_restart(source.parent, log, steps, end)
    history = [summarize(row)["fire"] for tick, row in steps.items() if tick > alarm]
    require(len(history) >= 60 and any(history), "Did not follow the fire")
    print(trial, "sprays", len(sprays), "peak flames", max(history), "after", len(history), "steps", history[-1],
          "oak fuel left", end.cells[root] & 15)

    if late or trial in ("day", "empty"):
        # Compare the actual pre-ignition snapshots, after withholding
        # water. On daytime calls the Warden can start away from the post.
        station, worker = assignment
        actor, = [e["Components"] for e in saved["Entities"] if e["Id"] == worker]
        duty = actor["BehaviorManager"]
        if late:
            require(duty["RunningBehavior"] == station + ":WaitInsideIdlyWorkplaceBehavior",
                    "Warden was away from the post")
        conditions = (before.time, before.phase, before.seed, before.cells, before.air, observed,
                      station, worker, actor["Character"]["Position"], duty["RunningBehavior"], duty["RunningExecutorId"])
        return Response(alarm, conditions, steps, closing, extinguished, ready)


def compare(response, control, source):
    modes = tuple((folder/"warden-shift").read_text() for folder in (response, control))
    reopen = modes == ("late-reopen", "late-empty")
    extension = reopen or modes == ("late-extra", "late-empty")
    require(extension or modes in (("day", "empty"), ("late", "late-empty")), "Expected matched Warden trials")
    a, b = (audit(folder, source) for folder in (response, control))
    require(digest(response/"player-package.json") == digest(control/"player-package.json"), "Different packages")
    require(a.start == b.start and a.conditions == b.conditions,
            "Different Warden, task, starting position, clock or fire conditions")
    if extension:
        require(a.water_ready_age is not None and b.closing < a.water_ready_age == b.water_ready_age and b.spray is None,
                "Expected the same water delivery after closing")
        if reopen:
            require(a.water_ready_age < 12, "Supply arrived after reopening")
            if a.spray is None:
                require(a.steps == b.steps, "The field changed without a spray")
                print("The Warden came back on shift without spraying. Both oaks kept burning.")
                return
            # A trip started during the second shift can finish after hours.
            require(a.spray - a.start > 12, "Spray before the new hours took effect")
        else:
            require(a.spray is not None and a.water_ready_age < a.spray - a.start < a.closing,
                    "The extra hour must enable a spray after normal closing")
    else:
        require(a.spray is not None, "Missing spray record")
        require(a.closing == b.closing == (6 if modes[0] == "late" else 32), "Unexpected shift end")
    if modes[0] == "day":
        require(b.spray is not None and a.spray < b.spray < a.start + a.closing,
                "Expected both daytime sprays in order before closing")
    require_spray_difference(a.steps, b.steps, a.start, a.spray)
    print("Same watch and field until spray at", a.spray-a.start)


if __name__ == "__main__":
    if sys.argv[1] == "compare":
        compare(*map(Path, sys.argv[2:]))
    else:
        audit(*map(Path, sys.argv[1:]))
