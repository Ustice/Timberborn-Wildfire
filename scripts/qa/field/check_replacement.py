"""Check that a new sapling at a burned tile receives only its native fuel."""
import math
from pathlib import Path
import re
import sys
import json
import zipfile
from check_aftermath import pines
from check_scars import fuel_records
from check_window import verify_replacements

def check(original, archive, log):
    before=pines(original,original=True)
    after=pines(archive)
    replaced=verify_replacements(before,after,archive)
    assert replaced=={66}
    records=fuel_records(before,archive,after,replaced=replaced)
    assert len(records)==41 and records[66][1]==0
    assert "GROVE retired 1 absent exhausted owners" in log
    assert "GROVE scars restored 40 " in log
    assert "Exception:" not in log and "STAND done" in log
    assert "STAND start" not in log and "GROVE death" not in log
    restored={int(tile):(float(size),float(left)) for tile,size,left in
              re.findall(r"^GROVE scar tile=(\d+) initial=(\S+) remaining=(\S+)$",log,re.M)}
    assert restored.keys()==records.keys()-replaced
    for tile,(size,left) in restored.items():
        original_size,original_left=records[tile]
        assert math.isclose(size-left,original_size-original_left,abs_tol=1e-12,rel_tol=0)
    [fresh]=re.findall(r"^GROVE fresh tile=66 growth=(\S+) available=(\S+) dead=False$",log,re.M)
    growth,available=map(float,fresh)
    with zipfile.ZipFile(archive) as save:
        entities=json.loads(save.read("world.json"))["Entities"]
    [new]=[e for e in entities if e["Id"]==after[66][0]]
    assert math.isclose(new["Components"]["Growable"]["GrowthProgress"],growth,rel_tol=1e-6)
    assert math.isclose(14*growth,available,rel_tol=1e-6)
    print("Restored 40 losses, retired one exhausted owner, sapling has full native fuel",available)

if __name__=="__main__":
    check(sys.argv[1],sys.argv[2],Path(sys.argv[3]).read_text())
