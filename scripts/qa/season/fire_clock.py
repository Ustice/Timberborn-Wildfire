"""Check one-second fire steps against the settlement's native updates."""
from typing import NamedTuple

from check import require

GAME_TICK = 6_000_000
FIRE_STEP = 10_000_000


class Clock(NamedTuple):
    tick: int
    phase: int
    time: int


def check_clock(start, checkpoints, events):
    # Include the saved remainder when locating the first step after a reload.
    require(0 <= start.phase < FIRE_STEP, "Invalid initial fire phase")
    previous = start
    for clock in checkpoints:
        elapsed = (clock.time - start.time) * GAME_TICK + start.phase
        require(clock.time >= previous.time and divmod(elapsed, FIRE_STEP) == (clock.tick - start.tick, clock.phase),
                "Fire clock drifted relative to game time")
        previous = clock
    if events is None:  # Historical washout saves predate player dispatch recording.
        return
    require(len(events) == previous.tick - start.tick, "Missing or repeated fire completion in dispatch trace")
    for i, event in enumerate(events, 1):
        due = i * FIRE_STEP - start.phase
        require(event == ((due + GAME_TICK - 1) // GAME_TICK, start.tick + i),
                "Mistimed fire completion in dispatch trace")


def check_elapsed(opened, end, observed):
    require(observed is not None, "Missing dispatch trace")
    check_clock(opened, [end], observed)
