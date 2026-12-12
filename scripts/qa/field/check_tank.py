"""Compare paid and protected channel runs with free-water and dry controls."""
from pathlib import Path
import json
import re
import sys
import zipfile
from check_living_pair import pines, trial


def stock(archive):
    with zipfile.ZipFile(archive) as save:
        entities = json.loads(save.read("world.json"))["Entities"]
    return {(entity["Id"],key):good["Amount"] for entity in entities
            for key,data in entity["Components"].items() if key.startswith("Inventory:")
            for good in data.get("Storage",{}).get("Goods",[]) if good["Good"]=="Water"}


def compare(before, control, paid, allowed):
    dead, a = trial(before,control,allowed)
    actual, b = trial(before,paid,True)
    assert actual==dead and [r[1:] for r in a]==[r[1:] for r in b]
    log = (paid/"game.log").read_text()
    [receipt] = re.findall(r"^GROVE tank stock=(\d+) free=(\d+) floor=(\d+) after=(\d+) volume=(\d+)$",log,re.M)
    total,free,minimum,after,volume = map(int,receipt)
    cost = 30 if allowed else 0
    assert total==free==177 and total-after==cost and volume==cost//5
    assert (free-minimum>=30)==allowed
    reference = stock(control/"aftermath.timber")
    result = stock(paid/"aftermath.timber")
    assert reference.keys()==result.keys()
    assert sum(reference.values())==310 and sum(result.values())==310-cost
    assert sorted(reference[k]-result[k] for k in reference)==[0,0,cost]
    print("Protected",minimum,"paid",cost,"final inventory",sum(result.values()),"survivors",len(before)-len(dead))


if __name__=="__main__":
    original = pines(sys.argv[1],original=True)
    compare(original,Path(sys.argv[2]),Path(sys.argv[3]),True)
    if len(sys.argv)>4:
        compare(original,Path(sys.argv[4]),Path(sys.argv[5]),False)
