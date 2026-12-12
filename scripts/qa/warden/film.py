import sys
from pathlib import Path

from check import check, require

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "field"))
from response_film import encode


if __name__ == "__main__":
    folder = Path(sys.argv[1])
    check(folder)
    require((folder / "film").exists(), "Missing capture")
    for index, segment, output in [(1, "FILM", "trunk.mp4"), (2, "CROWN", "crown.mp4")]:
        encode(folder, segment, rf"^JET sample ([\d.]+) pass={index} crossed=True hit=True", output)
