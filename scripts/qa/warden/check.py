import base64
import json
import struct
import sys
import zipfile
from pathlib import Path


def require(ok, message):
    if not ok:
        raise ValueError(message)


def world(path):
    with zipfile.ZipFile(path) as archive:
        saved = json.loads(archive.read("world.json"))
    cells = saved["Singletons"]["WildfireRuntime"]["Snapshot"].splitlines()[1].split("\t")
    require(cells[:4] == ["FIRE", "100", "50", "23"], "Wrong world")
    tree = struct.unpack_from("<H", base64.b64decode(cells[5], validate=True), 21027 * 2)[0]
    return {e["Id"]: e["Components"] for e in saved["Entities"]}, int(cells[4]), tree


def stock(entity, name):
    goods = entity["Inventory:" + name]["Storage"]["Goods"]
    require(len(goods) == 1 and goods[0]["Good"] == "Water", "Expected only stored water")
    return goods[0]["Amount"]


def check(folder):
    first, start, before = world(folder / "copy" / (folder.name + ".timber"))
    last, end, after = world(folder / "after.timber")
    mode = (folder / "warden").read_text()
    require(mode in ("pause", "observe"), "Unexpected mode")
    paused = mode == "pause"
    log = (folder / "game.log").read_text()
    require("WARDEN finished" in log and not any(s in log for s in
            ("Exception:", "WARDEN failed", "wildfire_warden_gear status=unavailable", "Shader error")), "Trial failed")
    require("FIT Applying parts=4" in log and "FIT Returning parts=4" in log, "Missing gear")
    require(start == 84 and end == 91 and before == 37670, "Unexpected checkpoint")
    (beaver,) = [key for key, e in first.items() if "Wildfire.WardenExecutor" in e]
    station = first[beaver]["Wildfire.WardenExecutor"]["Station"].split(":")[0]
    require(last[station].get("PausableBuilding", {}).get("Paused", False) == paused, "Unexpected pause")
    require(stock(first[station], "Wildfire.WardenStation") == 20 and
            stock(last[station], "Wildfire.WardenStation") == (20 if paused else 19), "Unexpected station charge")
    for snapshot in (first, last):
        require(stock(snapshot[beaver], "Wildfire.WardenEquipment") == 1, "Wrong carried amount")
    if paused:
        require("FIT Idle parts=0" in log and "Wildfire.WardenExecutor" not in last[beaver] and
                "phase=Returning loaded=True" in log and after == before, "Expected an unused charge")
    else:
        require("phase=Returning loaded=False" in log and after == 6934 and
                last[beaver]["Wildfire.WardenExecutor"]["Phase"] == 2, "Expected delivery and refill")
    print(mode, "Warden verified at", end, "station", stock(last[station], "Wildfire.WardenStation"))


if __name__ == "__main__":
    check(Path(sys.argv[1]))
