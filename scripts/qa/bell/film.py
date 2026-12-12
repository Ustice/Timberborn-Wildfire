import sys
from pathlib import Path

from check import check, require

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "field"))
from response_film import encode


if __name__ == "__main__":
    folder = Path(sys.argv[1])
    check(folder)
    if (folder / "tower").exists():
        encode(folder, "TOWER", r"^ALARM still ([\d.]+) step=", "alarm.mp4")
    else:
        require((folder / "film").exists(), "Missing capture")
        encode(folder, "FILM", r"^POUR sample ([\d.]+) tilt=True arc=True hit=True", "pour.mp4")
