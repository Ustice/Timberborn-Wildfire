"""Check an unedited midgame colony across the onset of a hazardous season."""
import argparse
import json
import re
from pathlib import Path

from check import Reading, check_archive, check_player, digest, observed_steps, profile, require
from player_receipt import active_mods
from owned_grid import checkpoint
from frames import intervals, quiet_dispatches

SOURCE = "62abd26a62fb09ebd63fdf2da7682b64e7cd0a05c37f96174afd4f37eedf0c5b"


def audit(folder):
    check_archive(folder)
    require((folder / "completed-lock/lock.json").is_file() and (folder / "season").read_text() == "454",
            "Expected completed midgame watch")
    require(digest(folder / "copy" / (folder.name + ".timber")) == SOURCE, "Input changed")
    clock = folder / "season-clock"
    require(not clock.exists() or clock.read_text() == "3", "Unknown season timing")
    pace = 3 if clock.exists() else 1
    log = (folder / "game.log").read_text()
    require(not re.search(r"SEASON failed|Exception:|Shader error|^wildfire_\w+_failed ", log, re.M), "Native failure")
    observed, marker, _ = log.partition("SEASON finished day=454")
    require(marker and "wildfire_owned_runtime_initialized origin=new_world tick=0 " in observed, "Watch incomplete")
    if (folder / "stock-watch").exists():
        checks = [("resin", "1"), ("badwater", "1"), ("mixed", "2"), ("water", "0")]
        require(re.findall(r"^STOCK_REVIEW (\w+) lines=(\d+)$", observed, re.M) == checks,
                "Missing or repeated storage review")
        burns = [("edge", "True"), ("interior", "False")]
        require(re.findall(r"^STOCK_BURN (\w+) warning=(True|False)$", observed, re.M) == burns,
                "Expected an explosive stock warning only beside the flour warehouse")
        for name, _ in checks + burns:
            with (folder / f"stock-{name}.png").open("rb") as image:
                require(image.read(8) == b"\x89PNG\r\n\x1a\n", "Expected a stock review image")
    states = []
    for day, tag in [(452, "opening"), (453, "day-453"), (454, "end")]:
        record = Reading(folder / (tag + ".timber"), 128)
        states.append(record)
        require(record.date == (23, day - 434) and not record.drought, "Expected the first badtide day")
        require(record.time == day * 768 + (351 if day == 452 else 0), "Missed native boundary")
        require(record.seed == states[0].seed != 0 and 0 <= record.phase < 10_000_000 and
                (record.tick * 10_000_000 + record.phase) * pace == (record.time - states[0].time) * 6_000_000,
                "Unexpected seed or clock drift")
        require(re.search(fr"^SEASON {tag} day={day} .* hazard={day > 452} ", observed, re.M), "Weather mismatch")
        print(day, "fire", record.tick, "phase", record.phase, "adults/young", record.beavers,
              "inventory water", record.water, "positive water records", record.wet,
              "burning", sum(v >> 13 > 0 for v in record.cells), "smoky", sum(v & 56 > 0 for v in record.air))
    require(states[0].beavers == (92, 8), "Unexpected starting population")
    quiet = folder / "dispatch.tsv"
    if quiet.exists():
        trace = quiet.read_text()
        end = states[-1].tick
        steps = [(update, tick) for tick, update, _ in quiet_dispatches(trace, observed, 0, end)]
        intervals((folder / "frames.tsv").read_text(), observed, 0, end, quiet=trace)
    else:
        steps = observed_steps(folder, observed)
    # Five native updates per three ordinary fire seconds, rounded up at each boundary.
    require(steps == [((tick * 5 * pace + 2) // 3, tick) for tick in range(1, states[-1].tick + 1)],
            "Missing, repeated or mistimed dispatch")
    packaged = (folder / "player-package.json").exists()
    if not quiet.exists() and not packaged:
        profile(observed, 0, states[1].tick)
        profile(observed, states[1].tick, states[2].tick)
    rolls = [line for line in observed.splitlines() if line.startswith("wildfire_natural_ignition_")]
    require(len(rolls) == 1 and rolls[0].startswith("wildfire_natural_ignition_opportunity "), "Expected one roll")
    roll = dict(item.split("=", 1) for item in rolls[0].split()[1:])
    expected = 480 // pace
    require(roll["interval"] == "480" and int(roll["tick"]) == expected and
            steps[expected - 1] == (800, expected) and roll["seed"] == str(states[0].seed) and
            roll["drought"] == "false" and roll["drought_multiplier"] == "1" and roll["chance"] == "1/64" and
            roll["roll"] == "40" and roll["selected"] == "none", "Unexpected badtide ignition check")
    if packaged or "registered_workshops" in roll:
        require(roll.get("sampled") == "64" and roll.get("registered_workshops") == "8" and
                roll.get("sampled_workshops") == "8", "Expected all eight workshops inside the 64-owner sample")
    print(rolls[0])
    print("Clock divisor", pace, "hazard check at native update 800")
    return states, roll, pace


def branch_trial(folder, expected):
    info = json.loads((folder / "steam-build.json").read_text())
    journal = json.loads((folder / "completed-lock/lock.json").read_text())
    require(info["branch"] == journal.get("branch") == expected, "Wrong Steam branch")
    require(all(re.fullmatch(r"[1-9]\d*", info[key]) for key in ("build", "manifest")), "Missing Steam build")
    require((folder / "stock-watch").is_file() and not (folder / "season-clock").exists(),
            "Expected ordinary midgame stock review")
    log = (folder / "game.log").read_text()
    root = "Saves" if expected == "public" else "ExperimentalSaves"
    files = re.findall(r"^Opening file: (.*)$", log, re.M)
    require(len(files) == 1 and files[0].endswith(f"/{root}/{folder.name}/{folder.name}.timber"),
            "Save folder differs from branch")
    mods = active_mods(log)
    manifest = json.loads((folder / "probe/manifest.json").read_text())
    require(f"- Wildfire (v{info['mod']})" in mods
            and info["mod"] == manifest["Version"], "Wrong mod version")
    require(re.findall(r"^Starting game version (\S+)", log, re.M) == [info["version"]], "Game version changed")
    print(expected, "build", info["build"], "Mac depot", info["manifest"], "game", info["version"])
    code = info.get("managedSha256")
    if "managedSha256" in info or "managedCount" in info:
        require(isinstance(code, str) and re.fullmatch(r"[0-9a-f]{64}", code)
                and type(info.get("managedCount")) is int and info["managedCount"] > 0,
                "Incomplete managed assembly evidence")
    return (check_player(folder), mods), code


def check_branches(public, experimental):
    # Both channels can show the same in-game version, or even share a build.
    left, stable_code = branch_trial(public, "public")
    right, beta_code = branch_trial(experimental, "experimental")
    require(left == right, "Different player package or enabled mod order")
    if stable_code and beta_code:
        print("Game assembly manifests and DLLs", "match" if stable_code == beta_code else "differ")


def block_site(entity):
    point = entity["Components"].get("BlockObject", {}).get("Coordinates")
    return tuple(point[k] for k in "XYZ") if point else None


def native_sites(before, after, changed):
    """Describe both saves at a changed owner's base, including unowned cut remnants."""
    sites = {}
    for _, grid, world in (before, after):
        for i in changed:
            entity = world.get(grid.entities.get(grid.targets[i]))
            site = block_site(entity) if entity else None
            if site is not None:
                sites.setdefault(site, set()).add(i)

    def records(world):
        found = {site: [] for site in sites}
        for entity in world.values():
            site = block_site(entity)
            if site not in found:
                continue
            parts = entity["Components"]
            facts = [entity["Template"]]
            if parts.get("LivingNaturalResource", {}).get("IsDead"):
                facts.append("dead")
            if "GrowthProgress" in parts.get("Growable", {}):
                facts.append(f'growth={parts["Growable"]["GrowthProgress"]:.4f}')
            cut = parts.get("Yielder:Cuttable", {}).get("Yield")
            if cut:
                facts.append(f'{cut["Good"]}={cut["Amount"]}')
            found[site].append(" ".join(facts))
        return found

    left, right = records(before[2]), records(after[2])
    return [(site, len(sites[site]), sorted(left[site]), sorted(right[site])) for site in sorted(sites)]


def compare(before, after):
    old, first, old_pace = before
    new, second, new_pace = after
    require(first["seed"] == second["seed"] and first["roll"] == second["roll"], "Ignition sequence changed")
    for key in sorted(first):
        if first[key] != second[key]:
            print("Opportunity changed", key, first[key], second[key])
    for a, b in zip(old, new, strict=True):
        require(a.time == b.time and (a.tick * 10_000_000 + a.phase) * old_pace ==
                (b.tick * 10_000_000 + b.phase) * new_pace, "Misaligned checkpoints")
        changes = {i: x ^ y for i, (x, y) in enumerate(zip(a.cells, b.cells, strict=True)) if x != y}
        print("day", a.day, "changed cells", len(changes), "of", len(a.cells),
              "material", sum(bool(bits & 0x130f) for bits in changes.values()),
              "wetness", sum(bool(bits & 0x0c00) for bits in changes.values()),
              "heat or burning", sum(bool(bits & 0xe0f0) for bits in changes.values()),
              "transport", sum(x != y for x, y in zip(a.air, b.air)))
        if changes:
            left, right = checkpoint(a.path), checkpoint(b.path)
            sites = native_sites(left, right, changes)
            print("Changed owner sites", len(sites), "companion equal", left[1].companion == right[1].companion,
                  "pending equal", left[1].pending == right[1].pending)
            for site, count, first_site, last_site in sites[:8]:
                print("  Base", site, "changed cells", count, first_site, "->", last_site)
        if a.day == 452:
            require(not changes and a.air == b.air, "Opening fields differ")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("folder", type=Path)
    pair = parser.add_mutually_exclusive_group()
    pair.add_argument("--compare", type=Path, help="Completed run of the same unedited colony")
    pair.add_argument("--experimental", type=Path, help="Compare this public build with an Experimental trial")
    args = parser.parse_args()
    current = audit(args.folder)
    if args.experimental:
        check_branches(args.folder, args.experimental)
    other = args.experimental or args.compare
    if other:
        compare(audit(other), current)
