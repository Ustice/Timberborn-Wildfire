"""Audit a single fire-felled pine and the exported pile after a reload."""
from pathlib import Path
import sys
from check_salvage import flag, pines, world


def verify(original, folders):
    before=world(original)
    identity,dead=pines(original)[101]
    assert dead and not flag(before)
    for i,folder in enumerate(folders):
        log=(folder/"game.log").read_text()
        assert "STAND done" in log and "Exception:" not in log
        expected=f"SALVAGE fall original={2-2*i} pile={i} cuts={1-i} remaining=0 stacked=1"
        assert [row for row in log.splitlines() if row.startswith("SALVAGE fall ")]==[expected]
        after=world(folder/"harvest.timber")
        assert before["Singletons"]["WildfireGroveResearch"]==after["Singletons"]["WildfireGroveResearch"]
        assert not after["Singletons"]["TreeCuttingArea"]["CuttingArea"] and not flag(after)
        [tree]=[e["Components"] for e in after["Entities"] if e["Id"]==identity]
        assert tree["LivingNaturalResource"]["IsDead"]
        assert tree["Yielder:Cuttable"]["Yield"]=={"Good":"Log","Amount":0}
        assert tree["Inventory:GoodStack"]["Storage"]["Goods"]==[{"Good":"Log","Amount":1}]
        print(expected)


if __name__=="__main__":
    assert len(sys.argv)==4
    verify(Path(sys.argv[1]),list(map(Path,sys.argv[2:])))
