"""Check which game, mod, settlement and recorder produced a frame sample."""
import json
import re
import sys
from pathlib import Path

sys.path.append(str(Path(__file__).resolve().parents[1] / "field"))
from player_receipt import active_mods, check_archive, check_build, check_package, digest

SOURCE = "62abd26a62fb09ebd63fdf2da7682b64e7cd0a05c37f96174afd4f37eedf0c5b"


def require(condition, message):
    if not condition:
        raise ValueError(message)


def verify_control(probe):
    expected = {"manifest.json", "Scripts/FrameRecorder.dll"}
    files = set()
    for path in probe.rglob("*"):
        require(not path.is_symlink(), "No links allowed in the control")
        if path.is_dir():
            continue
        require(path.is_file(), "Unexpected control entry")
        files.add(path.relative_to(probe).as_posix())
    require(files == expected, "Control must contain only the recorder")


def checked_source(folder, local_source):
    source = folder / "copy" / (folder.name + ".timber")
    require((folder / "local-source").exists() == (local_source is not None), "Mismatched trial type")
    require(digest(source) == (SOURCE if local_source is None else local_source), "Input changed")
    return source


def check_probe(folder, mode, local_source, sweep):
    missing = check_archive(folder)
    require((folder / "baseline").read_text() == mode, "Wrong comparison side")
    checked_source(folder, local_source)
    probe = folder / "probe"
    if mode == "control":
        verify_control(probe)
    else:
        assemblies = {p.name for p in (probe / "Scripts").iterdir()}
        assemblies.update(missing)
        require(assemblies == {"FrameRecorder.dll", "Wildfire.Core.dll", "Wildfire.Timberborn.dll"},
                "Unexpected Wildfire build")
        if sweep:
            check_package(folder, "FrameRecorder")


def check_session(folder, mode, log):
    if (folder / "steam-build.json").exists():
        info, mods = check_build(folder, log, recorder=mode == "control")
        if mode == "wildfire":
            probes = re.findall(r"^wildfire_timberborn_compatibility_probe_result ", log, re.M)
            require(type(info.get("probes")) is int and info["probes"] == len(probes) > 0,
                    "Wrong compatibility probe count")
    else:
        mods = active_mods(log)
    title = "Frame Recorder" if mode == "control" else "Wildfire"
    require(len(mods) == 1 and mods[0].startswith(f"- {title} (v"),
            "Another mod is active or expected mod missing")


def check_timing_protocol(folder, other=None, *, sweep):
    folders = (folder,) if other is None else (folder, other)
    phases = (folder / "tick-phases").exists()
    presentation = (folder / "presentation").exists()
    for root in folders:
        require(phases == (root / "tick-phases").exists() == (root / "phases.tsv").exists()
                and (sweep or not phases), "Mixed or incomplete phase recordings")
        require(presentation == (root / "presentation").exists() == (root / "presentation.tsv").exists()
                and (phases or not presentation), "Mixed or incomplete presentation recordings")


def recording_log(folder, mode, local_source, *, sweep, budget):
    require((folder / "tick-budget").exists() == (folder / "budget.tsv").exists() == budget,
            "Synthetic delays cannot be mixed with ordinary frame recordings")
    require(not (folder / "local-verify").exists(), "Projection audit cannot provide frame timings")
    require(not (folder / "audit-fields").exists(), "Field audit cannot provide frame timings")
    if sweep:
        require(not (folder / "local-trace").exists(), "Speed comparisons exclude detailed profiling")
        require((folder / "speed-sweep").read_text() == "96", "Expected 96 ticks per speed")
    check_probe(folder, mode, local_source, sweep)
    log = (folder / "game.log").read_text()
    check_timing_events(log, sweep=sweep)
    check_session(folder, mode, log)
    return log


def check_timing_events(log, *, sweep):
    # Archived runs can predate their marker files. Independent reads
    # and extra simulation passes make even a quiet map unsuitable.
    require(not re.search(r"^wildfire_(?:field_updates|burn_material)_verified ", log, re.M),
            "Field audit cannot provide frame timings")
    require(not re.search(r"^wildfire_(?:settled_observation|settled_plan|population|field_rest|"
                          r"field_material|field_wetness)_verified ", log, re.M),
            "Projection audit cannot provide frame timings")
    if sweep:
        require(not re.search(r"^wildfire_(?:stage_cost|owned_runtime_profile|timberborn_step_profile) ", log, re.M),
                "Speed comparisons exclude detailed profiling")


# Screen.width and height are unchanged when Timberborn scales the scene.
# Keep the game's own labels and values separate from the recorder display.
GRAPHICS = {
    "Initializing Metal device caps": "device",
    "Display resolution": "resolution",
    "Full screen": "fullScreen",
    "Resolution scale": "scale",
    "VSync count": "vSync",
    "Frame rate limit": "frameLimit",
}


def graphics_settings(before):
    settings = {}
    target = None
    started = False
    for line in before.splitlines():
        if line.startswith("BASELINE start "):
            started = True
            continue
        if line.startswith("CAP target="):
            cap = re.fullmatch(r"CAP target=(-?\d+)", line)
            require(cap and not started and target is None, "Invalid or repeated runtime frame target")
            target = cap[1]
            continue
        label, separator, value = line.partition(":")
        if not separator or label not in GRAPHICS:
            continue
        key = GRAPHICS[label]
        value = value.strip()
        require(value or key == "frameLimit", f"Missing {label}")
        if started:
            require(settings.get(key) == value, f"{label} changed during recording")
        settings[key] = value
    if settings:
        missing = set(GRAPHICS.values()) - settings.keys()
        require(not missing, f"Incomplete graphics settings, missing {sorted(missing)}")
    if target is not None:
        settings["targetFrameRate"] = target
    return settings or None


def recording_settings(log, ticks, frames):
    events = list(re.finditer(r"^BASELINE (start|complete) (.*)$", log, re.M))
    require([event[1] for event in events] == ["start", "complete"] and
            events[1][2] == f"ticks={ticks} frames={frames}", "Incomplete capture")
    before = log[:events[1].start()]
    require(not re.search(r"Exception:|BASELINE failed|Shader error|^wildfire_\w+_failed ", log, re.M),
            "Native trial failed")
    version = re.findall(r"^Starting game version (.+)$", before, re.M)
    require(len(version) == 1, "Missing game build")
    display = events[0][2]
    require(display, "Missing display settings")
    return (display, version[0]), before


def check_steam_pair(first, second, *, roles=("control", "wildfire")):
    # Earlier recordings only have the game version in the log. Never mix
    # those with pinned trials or compare across a silent Steam update.
    paths = [folder / "steam-build.json" for folder in (first, second)]
    if not any(path.exists() for path in paths):
        return
    require(all(path.is_file() for path in paths), "Missing paired Steam receipt")
    a, b = (json.loads(path.read_text()) for path in paths)
    fields = {"branch", "build", "manifest", "managedSha256", "managedCount", "version"}
    extra = {"control": {"recorder"}, "wildfire": {"mod", "probes"}}
    for info, role in zip((a, b), roles, strict=True):
        require(isinstance(info, dict) and info.keys() == fields | extra[role], "Wrong Steam recording roles")
    require(all(a[key] and a[key] == b[key] for key in fields), "Different Steam builds or game assemblies")
