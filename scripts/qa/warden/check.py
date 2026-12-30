import base64
import json
import re
import struct
import sys
import zipfile
from pathlib import Path

sys.path.append(str(Path(__file__).resolve().parents[1] / "field"))
from player_receipt import check_archive, check_package


def require(ok, message):
    if not ok:
        raise ValueError(message)


def read_world(path):
    with zipfile.ZipFile(path) as archive:
        return json.loads(archive.read("world.json"))


def snapshot(saved):
    return saved["Singletons"]["WildfireRuntime"]["Snapshot"]


def world(path):
    saved = read_world(path)
    cells = snapshot(saved).splitlines()[1].split("\t")
    require(cells[:4] == ["FIRE", "100", "50", "23"], "Wrong world")
    grid = base64.b64decode(cells[5], validate=True)
    tree = tuple(struct.unpack_from("<H", grid, index * 2)[0] for index in (21027, 26027))
    return {e["Id"]: e["Components"] for e in saved["Entities"]}, int(cells[4]), tree


def stock(entity, name):
    if "Inventory:" + name not in entity:
        return 0  # Timberborn omits empty inventories from this save.
    goods = entity["Inventory:" + name]["Storage"]["Goods"]
    require(len(goods) == 1 and goods[0]["Good"] == "Water", "Expected only stored water")
    return goods[0]["Amount"]


def check_skirt(log):
    require(log.count("SKIRT mounted position=") == 1, "Expected one fitted garment")
    for marker in ("Applying min=", "Returning min=", "Idle hidden"):
        require(f"SKIRT {marker}" in log, f"Missing skirt observation {marker}")
    peaks = re.findall(r"^SKIRT peakDegrees=([0-9.]+)$", log, re.M)
    require(len(peaks) == 1 and 0.1 < float(peaks[0]) <= 4.585, "Missing or excessive hinge travel")
    print("Warden skirt mounted, followed duty and hid at idle. Peak hinge angle", peaks[0], "degrees")


def check(folder):
    first, start, before = world(folder / "copy" / (folder.name + ".timber"))
    last, end, after = world(folder / "after.timber")
    final, finish, outcome = world(folder / "outcome.timber")
    mode = (folder / "warden").read_text()
    jets = {"pause": 0, "recall": 1, "observe": 2, "empty": 2}[mode]
    paused = mode == "pause"
    stopped = jets < 2
    empty = mode == "empty"
    log = (folder / "game.log").read_text()
    require("WARDEN finished" in log and not any(s in log for s in
            ("Exception:", "WARDEN failed", "wildfire_warden_gear status=unavailable",
             "wildfire_warden_spray status=unavailable", "Shader error")), "Trial failed")
    if (folder / "skirt.timbermesh").exists():
        check_skirt(log)
    else:
        require("SKIRT mounted" not in log, "Unexpected clothing sample")
    require("FIT Applying parts=4" in log and "FIT Returning parts=4" in log, "Missing gear")
    require(start == 84 and end == 91 and finish == 126 and before == (37670, 37672), "Unexpected checkpoint")
    (beaver,) = [key for key, e in first.items() if "Wildfire.WardenExecutor" in e]
    station = first[beaver]["Wildfire.WardenExecutor"]["Station"].split(":")[0]
    require(last[station].get("PausableBuilding", {}).get("Paused", False) == paused, "Unexpected pause")
    if (folder / "gauge").exists():
        require("ICON verified WardenStation" in log and "GAUGE verified" in log, "Missing building review")
    require(stock(first[station], "Wildfire.WardenStation") == (0 if empty else 20) and
            stock(last[station], "Wildfire.WardenStation") == (0 if empty else 20 if paused else 19), "Unexpected station charge")
    require(stock(first[beaver], "Wildfire.WardenEquipment") == 1 and
            stock(last[beaver], "Wildfire.WardenEquipment") == (0 if empty else 1), "Wrong carried amount")
    if empty:
        require("Waiting for water" in log and "Wildfire.WardenExecutor" not in last[beaver] and
                after == (6934, 37671), "Expected a supply delay before the second trip")
        levels = [int(n) for n in re.findall(r"^GAUGE stock=(\d+) ", log, re.M)]
        require(levels[:3] == [0, 1, 0] and all(0 <= n <= 20 for n in levels), "Wrong refill sequence")
    elif paused:
        require("FIT Idle parts=0" in log and "Wildfire.WardenExecutor" not in last[beaver] and
                "phase=Returning loaded=True" in log and after == (37670, 37671), "Expected an unused charge")
    else:
        # Current same-save replay (.157) leaves a cool base and seven fuel
        # in the burning crown at 91. Keep the paired historical checkpoints
        # for older archived recordings rather than masking the heat bits.
        checkpoints = {((6934, 37671), (6918, 6918)), ((6918, 37703), (6918, 6919))}
        require("phase=Returning loaded=False" in log and after in {pair[0] for pair in checkpoints} and
                last[beaver]["Wildfire.WardenExecutor"]["Phase"] == 2, "Expected delivery and refill")
    require(f"JET verified count={jets} cleared=True" in log, "Missing nozzle check")
    require("FIT Idle parts=0" in log and "Wildfire.WardenExecutor" not in final[beaver], "Still responding")
    require(final[station].get("PausableBuilding", {}).get("Paused", False) == stopped, "Wrong station state")
    remaining = stock(final[station], "Wildfire.WardenStation")
    if empty:
        require(0 < remaining == levels[-1], "Gauge differs from final inventory")
    else:
        require(remaining == 20, "Unexpected final water")
    if stopped:
        require("phase=Returning loaded=True paused=True" in log, "Missing withdrawal")
        require(stock(final[beaver], "Wildfire.WardenEquipment") == 1, "Lost the unused charge")
    else:
        require("Inventory:Wildfire.WardenEquipment" not in final[beaver], "Expected empty pack")
    if empty:
        require(outcome[0] == 6918 and (outcome[1] & ~15) == 6912 and 0 < (outcome[1] & 15) <= 6,
                "Expected two wet cells after resupply")
    elif mode == "recall":
        base, crown = outcome
        require(base == 6918 and crown >> 13 and 0 < (crown & 15) < 7, "Expected a burning crown")
    else:
        if paused:
            require(outcome == (4096, 0), "Unexpected burnout")
        else:
            require((after, outcome) in checkpoints, "Unexpected final fuel or water")
    (pine,) = [key for key, e in first.items() if e.get("BlockObject", {}).get("Coordinates") ==
               {"X": 27, "Y": 10, "Z": 4} and "Yielder:Cuttable" in e]
    require(final[pine].get("LivingNaturalResource", {}).get("IsDead", False) == stopped, "Wrong pine outcome")
    if mode == "recall":
        require("PINE step=42 dead=True removed=False logs=2" in log, "Wrong yield while burning")
        check_salvage(folder, log, pine, beaver)
    else:
        require(f"WARDEN finished dead={paused} yieldRemoved={paused}" in log, "Unexpected wood yield")
    if paused:
        require(final[pine]["Yielder:Cuttable"]["Yield"]["Amount"] == 0, "Stump still has logs")
    print(mode, "jets", jets, "station at", end, stock(last[station], "Wildfire.WardenStation"), "final", remaining,
          "pine at", finish, "dead" if stopped else "alive", outcome)


def check_salvage(folder, log, pine, beaver):
    final, step, (base, crown) = world(folder / "salvage.timber")
    require(step == 186 and not (base >> 13 or crown >> 13), "Expected the fire to have gone out")
    require(final[pine]["LivingNaturalResource"]["IsDead"], "Expected the same dead pine")
    require(stock(final[beaver], "Wildfire.WardenEquipment") == 1, "Lost the returned charge")
    require((base & 15, crown & 15) == (0, 0), "Expected exhausted fuel")
    require("PINE step=102 dead=True removed=True logs=0" in log and
            final[pine]["Yielder:Cuttable"]["Yield"]["Amount"] == 0, "Expected a stump without wood")
    print("After recall the dead pine fell from two potential logs at 126 to zero at", step)


def fitting_run(folder, worn):
    require((folder / "warden").read_text() == "observe" and not (folder / "film").exists()
            and not (folder / "gauge").exists(), "Use the ordinary Warden camera for both fittings")
    require((folder / "skirt.timbermesh").is_file() == worn, "Expected plain gear first, then a fitted coat")
    check(folder)
    check_archive(folder)
    files = check_package(folder, "WardenObserver")
    for frame in (65, 77, 89):
        with (folder / f"gear-{frame:04d}-Applying.png").open("rb") as view:
            require(view.read(8) == b"\x89PNG\r\n\x1a\n", f"Missing paused view at frame {frame}")
    log = (folder / "game.log").read_text()
    hits = re.findall(r"^WARDEN step=(\d+) .* Water applied$", log, re.M)
    require(len(hits) == 2 and hits[0] == "1", "Expected two recorded applications")
    if worn:
        floor = re.findall(r"^SKIRT floorY=(-?\d+\.\d+) sample=(\d+)/(\d+)$", log, re.M)
        require(len(floor) == 1, "Expected the lowest visible hem sample")
        y, sample, total = floor[0]
        require(0 < int(sample) <= int(total), "Invalid hem sample index")
        require(float(y) >= 0,
                f"Hem below character ground at visible update {sample}/{total}, Y={y}")
        print(f"Minimum hem Y={y} at visible update {sample}/{total}")
    return files, hits


def compare_fitting(control, fitted):
    control_files, control_hits = fitting_run(control, False)
    fitted_files, fitted_hits = fitting_run(fitted, True)
    require(control_files == fitted_files, "Different player builds")
    require(control_hits == fitted_hits, "Water application timing changed during fitting")
    inputs = [(folder / "copy" / (folder.name + ".timber")).read_bytes() for folder in (control, fitted)]
    require(inputs[0] == inputs[1], "Different starting settlements")
    for checkpoint in ("after.timber", "outcome.timber"):
        require(snapshot(read_world(control / checkpoint)) == snapshot(read_world(fitted / checkpoint)),
                f"Wildfire state differs at {checkpoint}")
    print("Matching applications at", *(84 + int(t) for t in control_hits),
          "and matching saved fire state at 91 and 126. Inspect both sets of front, side and rear views.")


def compare(ordinary, recall):
    mode = (recall / "warden").read_text()
    require((ordinary / "warden").read_text() == "observe" and mode in ("recall", "empty"),
            "Expected observe followed by recall or empty")
    check(ordinary)
    check(recall)
    if mode == "empty":
        from supply import verify
        verify(ordinary / "copy" / (ordinary.name + ".timber"), recall / "copy" / (recall.name + ".timber"))
        for trial in (ordinary, recall):
            log = (trial / "game.log").read_text()
            steps = re.findall(r"^WARDEN step=(\d+) .* Water applied$", log, re.M)
            require(len(steps) == 2 and steps[0] == "1", "Unexpected application sequence")
            print((trial / "warden").read_text(), "second application at", 84 + int(steps[1]))
        return
    require(snapshot(read_world(ordinary / "after.timber")) == snapshot(read_world(recall / "after.timber")),
            "Simulation differed before recall")
    print("Matching Wildfire snapshots before the second trip was interrupted at step 91")


if __name__ == "__main__":
    if len(sys.argv) == 4 and sys.argv[1] == "--fitting":
        compare_fitting(Path(sys.argv[2]), Path(sys.argv[3]))
    elif len(sys.argv) == 3:
        compare(Path(sys.argv[1]), Path(sys.argv[2]))
    elif len(sys.argv) == 2:
        check(Path(sys.argv[1]))
    else:
        sys.exit("Expected a Warden run, an observe and recall pair, or --fitting CONTROL FITTED")
