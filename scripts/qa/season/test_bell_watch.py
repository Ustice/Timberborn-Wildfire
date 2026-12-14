import unittest
from contextlib import redirect_stdout
from io import StringIO
from pathlib import Path
from tempfile import TemporaryDirectory

from bell_watch import check_call, check_returns, clock, in_reach, loaded_returns
from delivery import TICK, INDEX, CELL
from incident import PINE


def opening():
    return "".join(f"BELL_CLOCK age={age} update={49 + round(age * 5 / 3)} speed={int(age > 0)}\n"
                   for age in range(101))


class BellWatchTests(unittest.TestCase):
    def test_worker_can_move_between_two_fire_steps(self):
        log = opening() + (
            "BELL_PANEL age=0 update=49 text=Calling volunteers / "
            "Workplaces allowing brigade duty in this district · 13 / Potential coverage\n"
            "BELL_PANEL age=0 update=50 text=A volunteer is collecting water / "
            "Workplaces allowing brigade duty in this district · 13 / Potential coverage\n")
        rows = [(str(PINE.hit), "a", "FetchingWater", "False", "True", "True", "-", "-", "Inactive")]
        with redirect_stdout(StringIO()) as report:
            check_call(log, 13, rows, [])
        self.assertIn("updates until panel shows collection 1 ", report.getvalue())

    def test_resuming_a_deposit_does_not_count_another_failed_delivery(self):
        phases = ["ApproachingFire", "Returning", "Idle", "Returning", "ApproachingFire", "Returning"]
        rows = [(str(PINE.hit + step), "a", phase, "True", "-", "-", "-", "-", "-")
                for step, phase in enumerate(phases)]
        self.assertEqual([first for *_, first in loaded_returns(rows)], [True, False, True])

    def test_two_workers_can_turn_back_on_one_frame(self):
        members = ["a"*32, "b"*32]
        tick = str(PINE.hit)
        rows = [(tick, actor, "Returning", "True", "True", "True", "-", "target_unusable", "Inactive")
                for actor in members]
        log = "".join(f"TURN_BACK tick={tick} actor={actor} safe=True at=0.5,0.5,0\n" for actor in members)
        with TemporaryDirectory() as directory, redirect_stdout(StringIO()) as report:
            folder = Path(directory)
            (folder/"fire-cells.bin").write_bytes(
                TICK.pack(PINE.hit) + INDEX.pack(0) + CELL.pack(8192) + INDEX.pack(-1))
            check_returns(folder, log, rows)
            self.assertEqual(report.getvalue().count("(0, True, 1)"), 2)
            with self.assertRaises(ValueError):
                check_returns(folder, log, rows[::-1])

    def test_reach_respects_height_and_diagonal_distance(self):
        cell = 4 + 50 * 12 + 2500 * 7
        self.assertTrue(in_reach((2.25, 12.5, 5), cell))
        self.assertFalse(in_reach((2.25, 12.0, 5), cell))
        self.assertFalse(in_reach((4.5, 12.5, 4), cell))
        self.assertFalse(in_reach((4.5, 12.5, 8), cell))

    def test_only_accept_an_unbroken_normal_speed_opening(self):
        log = opening()
        self.assertEqual(clock(log)[-1], 216)
        for bad in (log.replace("age=26 ", "age=27 "), log.replace("update=61", "update=62"),
                    log.replace("speed=1", "speed=3", 1), log[:-1].rsplit("\n", 1)[0]):
            with self.assertRaises(ValueError):
                clock(bad)

    def test_zero_participation_needs_the_action_and_count_while_paused(self):
        log = opening() + ("BELL_PANEL age=0 update=49 text=Enable fire brigade duty / "
                           "Workplaces allowing brigade duty in this district · 0 / Potential coverage\n")
        check_call(log, 0, [], [])
        for bad in (log.replace("· 0", "· 1"), log.replace("Enable fire brigade duty", "Waiting"),
                    log.replace("PANEL age=0 update=49", "PANEL age=1 update=51")):
            with self.assertRaises(ValueError):
                check_call(bad, 0, [], [])
