"""Encode only a verified Fire Bell run with an observed application."""
import sys
from pathlib import Path

from check import audit
from snapshot import require

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "field"))
from response_film import encode

if __name__ == "__main__":
    folder = Path(sys.argv[1])
    require((folder / "crew-film").exists() and (folder / "staffed").exists(), "Expected a crew recording")
    audit(folder)
    encode(folder, "CREW", r"^BRIGADE applied ([\d.]+) step=", "crew.mp4")
