"""Build a disposable SQLite index of matched 288-tick settlement replays."""
import argparse
from contextlib import closing
import json
from pathlib import Path
import sqlite3

import frame_windows
import phases
import presentation
from compare import audit_trial, local_schedule, paired_conditions
from frame_clock import FireClock, saved_clock
from population import read_population
from recording import check_steam_pair, digest, require

SCHEMA = """
CREATE TABLE runs(
  run INTEGER PRIMARY KEY, trial TEXT UNIQUE, version TEXT, package_sha256 TEXT,
  save_sha256 TEXT, saved_step INTEGER, phase INTEGER, origin INTEGER,
  steam_build TEXT, display TEXT, graphics TEXT
);
CREATE TABLE population(
  tick INTEGER PRIMARY KEY, working INTEGER, adults INTEGER, children INTEGER, bots INTEGER
);
CREATE TABLE ticks(
  run INTEGER, tick INTEGER, speed INTEGER, due INTEGER,
  callback_ms REAL, before_ms REAL, regular_to_late_ms REAL, late_to_schedule_ms REAL,
  after_ms REAL, buckets_ms REAL, schedule_to_late_update_ms REAL,
  late_update_to_end_ms REAL, end_to_update_ms REAL,
  PRIMARY KEY(run,tick)
) WITHOUT ROWID;
CREATE TABLE frames(
  run INTEGER, tick INTEGER, offset INTEGER, unity_ms REAL, cpu_ms REAL,
  PRIMARY KEY(run,tick,offset)
) WITHOUT ROWID;
CREATE TABLE presentation(
  run INTEGER, tick INTEGER, to_end_ms REAL, after_end_ms REAL,
  prior_wait_ms REAL, wait_ms REAL, render_ms REAL, gpu_ms REAL,
  present_gap_ms REAL, present_offset INTEGER, following_gap_ms REAL,
  PRIMARY KEY(run,tick)
) WITHOUT ROWID;
CREATE TABLE collections(
  run INTEGER, interval INTEGER, from_tick INTEGER, to_tick INTEGER,
  gap_ms REAL, collections INTEGER, PRIMARY KEY(run,interval)
) WITHOUT ROWID;
CREATE VIEW windows AS
  SELECT run,tick,max(CASE WHEN offset=0 THEN unity_ms END) AS tick_ms,
         max(unity_ms) AS peak_ms, count(*) AS frames, sum(unity_ms>=25) AS slow_frames
  FROM frames GROUP BY run,tick;
CREATE VIEW steady AS
  SELECT version,ticks.*,tick_ms,peak_ms,frames,slow_frames
  FROM ticks JOIN windows USING(run,tick) JOIN runs USING(run)
  WHERE (tick-1)%96 BETWEEN 2 AND 94;
"""


def record(db, folder, mode, trial, clock, seal, origin):
    # The control has no fire, but must use the same saved phase to mark
    # when each player would have stepped.
    costs = phases.read(folder, clock)
    windows = frame_windows.read(folder, 288, clock)
    require(len(costs) == 288 and len(windows) == 287, "Incomplete speed sweep")
    steam = json.loads((folder / "steam-build.json").read_text())
    package = digest(folder / "player-package.json") if mode == "wildfire" else None
    row = db.execute("INSERT INTO runs VALUES(NULL,?,?,?,?,?,?,?,?,?,?)", (
        folder.name, steam.get("mod", "control"), package, seal, clock.saved_step,
        clock.phase, origin, steam["build"], trial.conditions["display"], json.dumps(trial.graphics)))
    run = row.lastrowid
    db.executemany("INSERT INTO ticks VALUES(?,?,?,?,?,?,?,?,?,?,?,?,?)", (
        (run, tick, c["speed"], c["due"],
         c["total"], c["before"], c["regularToLate"], c["lateToScheduling"],
         c["after"], c["buckets"], *(c.get(k) for k in phases.TAIL_TIMINGS))
        for tick, c in enumerate(costs, 1)))
    # Unity reports the interval one frame later. The existing reader handles
    # this offset and drops the incomplete last tick. CPU timings can end early.
    db.executemany("INSERT INTO frames VALUES(?,?,?,?,?)", (
        (run, w.tick, i, ms, w.cpu_frames[i] if i < len(w.cpu_frames) else None)
        for w in windows for i, ms in enumerate(w.frames)))
    db.executemany("INSERT INTO collections VALUES(?,?,?,?,?,?)", (
        (run, i, r.first, r.last, r.ms, r.collections)
        for i, r in enumerate(trial.rows, 1) if r.collections))
    if (folder / "presentation").exists():
        brackets = presentation.read(folder)
        # Both readers validate their own timeline. Check the actual frame
        # numbers too before joining them on tick, even at a fixed frame rate.
        unity = (int(row.split()[1]) for row in (folder / "unity.tsv").read_text().splitlines())
        ends = [int(row.split()[5]) for row in (folder / "phases.tsv").read_text().splitlines()]
        require(list(dict.fromkeys(unity)) == [0, *ends], "Mismatched presentation tick frames")
        db.executemany("INSERT INTO presentation VALUES(?,?,?,?,?,?,?,?,?,?,?)", (
            (run, r.tick, r.to_end_ms, r.after_end_ms, r.prior_wait_ms,
             r.timing.wait_ms, r.timing.render_ms, r.timing.gpu_ms, r.gap, r.offset, r.following)
            for r in brackets))
    return phases.timings(costs)


def build(db, players, control=None, resumed=False):
    first = players[0]
    seal = (first / "local-source").read_text()
    clock = saved_clock(first / "copy" / (first.name + ".timber")) if resumed else FireClock()
    schedule = local_schedule(first)
    residents = read_population(first)
    require(residents, "Missing population recording")
    db.executescript(SCHEMA)
    origin, work = schedule
    db.executemany("INSERT INTO population VALUES(?,?,?,?,?)",
                   ((i, work[i], *counts) for i, counts in enumerate(residents)))
    trials = [(folder, "wildfire") for folder in players]
    if control is not None:
        trials.append((control, "control"))
    require(len({p.name for p, _ in trials}) == len(trials), "Repeated trial name")
    has_presentation = (first / "presentation").exists()
    reference = None
    for folder, mode in trials:
        require((folder / "local-source").read_text() == seal, "Different local sources")
        require(not (folder / "step-times.tsv").exists(), "Extra step instrumentation")
        require((folder / "presentation").exists() == (folder / "presentation.tsv").exists()
                == has_presentation, "Mixed or missing presentation timings")
        check_steam_pair(first, folder, roles=("wildfire", mode))
        trial = audit_trial(folder, mode, 288, local_source=seal, sweep=True,
                            fire=clock if resumed and mode == "wildfire" else None)
        if reference is not None:
            paired_conditions(reference, trial, 288)
            require(local_schedule(folder) == schedule, "Different local clock or work schedule")
            require(read_population(folder) == residents, "Different population")
        timings = record(db, folder, mode, trial, clock, seal, origin)
        if reference is None:
            reference, columns = trial, timings
        else:
            require(timings == columns, "Mixed frame tail recordings")


def write(output, players, control=None, resumed=False):
    with closing(sqlite3.connect(":memory:")) as db:
        build(db, players, control, resumed)
        data = db.serialize()
    with output.open("xb") as file:
        file.write(data)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("output", type=Path)
    parser.add_argument("players", nargs="+", type=Path)
    parser.add_argument("--control", type=Path)
    parser.add_argument("--resumed", action="store_true", help="Use the source save's Wildfire clock")
    write(**vars(parser.parse_args()))
