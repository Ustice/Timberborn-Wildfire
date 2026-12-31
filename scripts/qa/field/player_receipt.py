"""Check the archived mod against what the launcher staged and the player kit it copied."""
import hashlib
import json
import re
import subprocess
from pathlib import Path

ADAPTER = "Scripts/Wildfire.Timberborn.dll"


def digest(file):
    try:
        return hashlib.sha256(file.read_bytes()).hexdigest()
    except FileNotFoundError:
        if file.parts[-3:-1] != ("probe", "Scripts") or file.suffix != ".dll":
            raise
        folder = file.parents[2]
        if not (folder / "recorded-assemblies.json").is_file():
            raise
        missing = check_archive(folder)
        if file.name not in missing:
            raise
        return missing[file.name]


def check_archive(folder):
    verify = Path(__file__).resolve().parents[1] / "season/verify-archive.ts"
    output = subprocess.check_output(["bun", str(verify), str(folder)], text=True).strip()
    missing = json.loads(output) if output else {}
    if not isinstance(missing, dict) or any(
        not re.fullmatch(r"[A-Za-z0-9][A-Za-z0-9_.-]*\.dll", name) or
        not isinstance(value, str) or not re.fullmatch(r"[a-f0-9]{64}", value)
        for name, value in missing.items()
    ):
        raise ValueError("Unexpected assembly receipt")
    return missing


def active_mods(log):
    lists = re.findall(r"^Modded: true[^\n]*\n((?:- [^\n]+(?:\n|$))+)", log, re.M)
    if len(lists) != 1:
        raise ValueError("Expected a single active mod list")
    return lists[0].splitlines()


def check_package(folder, observer, receipt="player-package.json"):
    files = json.loads((folder / receipt).read_text())
    probe = folder / "probe"
    actual = {p.relative_to(probe).as_posix() for p in probe.rglob("*") if p.is_file()}
    extra = f"Scripts/{observer}.dll"
    required = {"manifest.json", "Scripts/Wildfire.Core.dll", ADAPTER}
    missing = check_archive(folder) if (folder / "recorded-assemblies.json").is_file() else {}
    recorded = {"Scripts/" + name: value for name, value in missing.items()}
    actual.update(recorded)
    if (not isinstance(files, dict) or extra in files or actual != set(files) | {extra}
            or not required <= files.keys()
            or any((recorded.get(name) or digest(probe / name)) != expected for name, expected in files.items())):
        raise ValueError("Probe differs from local package")

    # A staged file can match the kit even if a different copy was enabled.
    version = json.loads((probe / "manifest.json").read_text()).get("Version")
    log = (folder / "game.log").read_text()
    active = [line for line in active_mods(log) if line.startswith("- Wildfire (")]
    if not version or active != [f"- Wildfire (v{version})"]:
        raise ValueError("Expected one active Wildfire entry matching the staged version")
    return files


def check_build(folder, log, *, recorder=False):
    """Match Steam's record to the branch, save and versions actually loaded."""
    receipt = folder / "steam-build.json"
    if not receipt.is_file():
        raise ValueError(f"{folder.name} lacks a Steam build receipt. Set WILDFIRE_QA_BRANCH to the "
                         "installed branch (experimental or public) before launching the trial.")
    info = json.loads(receipt.read_text())
    journal = json.loads((folder / "completed-lock/lock.json").read_text())
    branch = info["branch"]
    if branch not in ("public", "experimental") or journal.get("branch") != branch:
        raise ValueError("Wrong Steam branch")
    if not all(re.fullmatch(r"[1-9]\d*", info[key]) for key in ("build", "manifest")):
        raise ValueError("Missing Steam build")
    root = "Saves" if branch == "public" else "ExperimentalSaves"
    files = re.findall(r"^Opening file: (.*)$", log, re.M)
    if len(files) != 1 or not files[0].endswith(f"/{root}/{folder.name}/{folder.name}.timber"):
        raise ValueError("Save folder differs from branch")
    mods = active_mods(log)
    manifest = json.loads((folder / "probe/manifest.json").read_text())
    title, key = ("Frame Recorder", "recorder") if recorder else ("Wildfire", "mod")
    if info.get(key) != manifest["Version"] or f"- {title} (v{manifest['Version']})" not in mods:
        raise ValueError("Wrong mod version")
    if re.findall(r"^Starting game version (\S+)", log, re.M) != [info["version"]]:
        raise ValueError("Game version changed")
    if "managedSha256" in info or "managedCount" in info:
        code = info.get("managedSha256")
        if not (isinstance(code, str) and re.fullmatch(r"[0-9a-f]{64}", code)
                and type(info.get("managedCount")) is int and info["managedCount"] > 0):
            raise ValueError("Incomplete managed assembly evidence")
    return info, mods


def adapter_run(folder, log, package, results):
    """Pair only validated player kits. Each trial keeps its own separate observer."""
    build, mods = check_build(folder, log)
    files = package.copy()
    adapter = files.pop("Scripts/Wildfire.Timberborn.dll")
    return adapter, {
        **results,
        "starting save": digest(folder / "copy" / (folder.name + ".timber")),
        "Steam build": build,
        "active mods": mods,
        "player files outside the adapter": files,
    }


def compare_adapters(control, candidate):
    before, expected = control
    after, actual = candidate
    if before == after:
        raise ValueError("Both runs used the same adapter")
    if expected.keys() != actual.keys():
        raise ValueError("Different observations")
    for key in expected:
        if expected[key] != actual[key]:
            raise ValueError(f"Different {key}")
    return before[:12], after[:12]
