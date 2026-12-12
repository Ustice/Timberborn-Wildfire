"""Check a disposable grove export and compare resumed checkpoints to a dry control."""
from pathlib import Path
import base64
import json
import struct
import sys
import zipfile

def read_checkpoint(archive):
    with zipfile.ZipFile(archive) as save:
        state = json.loads(save.read("world.json"))["Singletons"]["WildfireGroveResearch"]
    data = base64.b64decode(state["PacedDryV1"], validate=True)
    if struct.unpack_from("<ii", data) != (0x02465247, 312) or len(data) != 2361824:
        raise ValueError("Expected the 47-pine v2 payload at step 312")
    return data

def compare(reference, resumed):
    expected = [line.split()[:6] for line in reference.splitlines()]
    actual = [line.split()[2:8] for line in resumed.splitlines() if line.startswith("STAND data ")]
    if "GROVE resumed at 312" not in resumed:
        raise ValueError("Missing native restore marker")
    if [int(row[1]) for row in expected] != list(range(4,2401,4)):
        raise ValueError("Incomplete dry control")
    if actual != expected[78:]:
        raise ValueError("Native resume differs from continuous control")

if __name__ == "__main__":
    read_checkpoint(sys.argv[1])
    compare(Path(__file__).with_name("paced.trace").read_text(), Path(sys.argv[2]).read_text())
    print("Validated checkpoint header and all 522 resumed aggregate samples")
