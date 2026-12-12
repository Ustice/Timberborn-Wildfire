"""Check a disposable grove export and compare resumed checkpoints to a dry control."""
from pathlib import Path
import base64
import json
import math
import struct
import sys
import zipfile

def read_checkpoint(archive):
    with zipfile.ZipFile(archive) as save:
        state = json.loads(save.read("world.json"))["Singletons"]["WildfireGroveResearch"]
    data = base64.b64decode(state["PacedDryV1"], validate=True)
    if struct.unpack_from("<ii", data) != (0x02465247, 312) or len(data) != 2361824:
        raise ValueError("Expected the 47-pine v2 payload at step 312")
    # Validate the checkpoint itself before comparing subsequent ticks.
    offset = 8
    fuel = {}
    for tile in range(128):
        dose, present = struct.unpack_from("<fB", data, offset)
        offset += 5
        if not math.isfinite(dose) or dose < 0 or present not in (0,1):
            raise ValueError(f"Invalid heat or presence flag at {tile}")
        if present:
            left, heat, wet, rate, initial = struct.unpack_from("<5d", data, offset)
            offset += 40
            if not (0 <= left <= initial == 14 and math.isfinite(heat) and heat >= 0
                    and 0 <= wet <= 1 and 0 <= rate <= 1):
                raise ValueError(f"Invalid tree state at {tile}")
            fuel[tile] = (initial-left, rate)
    if len(fuel) != 47 or 67 not in fuel:
        raise ValueError("Expected the connected pine stand")
    spent = sum(loss for loss, _ in fuel.values())
    far = sum(loss for tile, (loss, _) in fuel.items() if tile%16 > 7)
    burning = sum(rate > 0 for _, rate in fuel.values())
    expected = Path(__file__).with_name("paced.trace").read_text().splitlines()[77].split()
    if expected[1:6] != ["312","0.000000",str(burning),f"{spent:.6f}",f"{far:.6f}"]:
        raise ValueError("Saved fuel differs from the dry control")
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
