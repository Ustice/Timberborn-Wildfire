"""Check the archived mod against what the launcher staged and the player kit it copied."""
import hashlib
import json
import re
import subprocess
from pathlib import Path


def digest(file):
    return hashlib.sha256(file.read_bytes()).hexdigest()


def check_archive(folder):
    verify = Path(__file__).resolve().parents[1] / "season/verify-archive.ts"
    subprocess.run(["bun", str(verify), str(folder)], check=True)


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
    required = {"manifest.json", "Scripts/Wildfire.Core.dll", "Scripts/Wildfire.Timberborn.dll"}
    if (not isinstance(files, dict) or extra in files or actual != set(files) | {extra}
            or not required <= files.keys()
            or any(digest(probe / name) != expected for name, expected in files.items())):
        raise ValueError("Probe differs from local package")

    # A staged file can match the kit even if a different copy was enabled.
    version = json.loads((probe / "manifest.json").read_text()).get("Version")
    log = (folder / "game.log").read_text()
    active = [line for line in active_mods(log) if line.startswith("- Wildfire (")]
    if not version or active != [f"- Wildfire (v{version})"]:
        raise ValueError("Expected one active Wildfire entry matching the staged version")
    return files
