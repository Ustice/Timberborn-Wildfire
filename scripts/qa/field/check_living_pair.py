"""Verify paired native fire trials from private archives and local player logs."""
from pathlib import Path
import csv
import json
import re
import sys
from check_aftermath import compare, pines


def trial(before, folder, wet):
    after = pines(folder / "aftermath.timber")
    log = (folder / "game.log").read_text()
    compare(before, after, log)
    assert "GROVE native dead=0 immature=25 fuel=591.985302" in log
    rows = [r.split()[2:8] for r in log.splitlines() if r.startswith("STAND data ")]
    assert [(r[0],int(r[1])) for r in rows] == [(str(wet),i) for i in range(24,4801,24)]
    return {i for i in before if after[i][1]},rows


if __name__ == "__main__":
    before = pines(sys.argv[1], original=True)
    dry, a = trial(before,Path(sys.argv[2]),False)
    wet, b = trial(before,Path(sys.argv[3]),True)
    assert [r[1:] for r in a[:40]] == [r[1:] for r in b[:40]]
    assert all(float(r[2]) == 0 for r in a)
    assert all(float(r[2]) > 4.9 for r in b[40:60])
    assert all(float(r[5]) == 0 for r in b)
    assert float(a[-1][5]) > 0
    print("Saved",len(dry-wet),"additional losses",len(wet-dry))
    if len(sys.argv) == 5:
        spill, c = trial(before,Path(sys.argv[4]),True)
        assert [r[1:] for r in c[:40]] == [r[1:] for r in a[:40]]
        assert b[40][2] == c[40][2] == "5.000000"
        assert float(c[-1][5]) > 0
        assert wet < dry and spill < dry
        print('Only survived in open run', sorted(wet - spill))
        for label, rows in (("channel", b), ("open", c)):
            mean = sum(float(r[2]) for r in rows[40:60]) / (20 * 5)
            print(label, "mean depth over first 12 seconds", mean)
        print("Open terrain relative to dry",len(dry-spill),"saved,",len(spill-dry),"extra deaths")
        board = Path(__file__).resolve().parents[3] / "docs/research/grove"
        deaths = {}
        for name, folder in zip(("dry", "channel", "open"),sys.argv[2:]):
            log = (Path(folder) / "game.log").read_text()
            times = {int(tile):int(tick) for tick,tile in re.findall(r"^GROVE death (\d+) (\d+) ", log, re.M)}
            deaths[name] = {tile:times.get(tile) for tile in sorted(before)}
        (board / "mortality.js").write_text("const groveDeaths = " + json.dumps(deaths) + "\n")
        with (board / "living.csv").open("w") as output:
            writer = csv.writer(output,lineterminator="\n")
            writer.writerow(["trial","game_seconds","strip_mean_depth","burning","spent","downwind_spent"])
            for name, rows in (("dry",a),("channel",b),("open",c)):
                for _, tick, summed, burning, spent, far in rows:
                    writer.writerow([name,int(tick)/40,float(summed)/5,burning,spent,far])
