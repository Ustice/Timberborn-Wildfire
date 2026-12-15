"""Check the archived mod against what the launcher staged and the player kit it copied."""
import hashlib
import json
import subprocess
from pathlib import Path


def digest(file):
    return hashlib.sha256(file.read_bytes()).hexdigest()


def check_archive(folder):
    verify = Path(__file__).resolve().parents[1] / "season/verify-archive.ts"
    subprocess.run(["bun", str(verify), str(folder)], check=True)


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
    return files
