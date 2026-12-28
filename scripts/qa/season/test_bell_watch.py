import unittest
from contextlib import redirect_stdout
from io import StringIO
from pathlib import Path
from tempfile import TemporaryDirectory

from bell_watch import check_call, check_returns, clock, in_reach, loaded_returns
from delivery import TICK, INDEX, CELL
from district import observed_duties
from incident import PINE
from pond import check_bank


def opening():
    return "".join(f"BELL_CLOCK age={age} update={49 + round(age * 5 / 3)} speed={int(age > 0)}\n"
                   for age in range(101))


class BellWatchTests(unittest.TestCase):
    def test_bypass_ends_at_the_first_empty_bucket(self):
        actor = "a" * 32
        entry = f"BYPASS tick=3 actor={actor}\n"
        loaded = (f"DUTY tick=3 actor={actor} phase=ApproachingFire loaded=True owned=True bound=True "
                  "applied=- abort=- escape=Inactive\n")
        empty = f"DUTY tick=3 actor={actor} phase=Returning loaded=False owned=True bound=False "
        returned = empty + "applied=- abort=- escape=Inactive\n"
        poured = empty + "applied=34,22,4 abort=- escape=Inactive\n"

        def outcomes(log):
            return observed_duties(log)[1]

        self.assertEqual(outcomes(loaded + entry), {"still loaded": 1})
        self.assertEqual(outcomes(loaded + entry + poured), {"applied": 1})
        self.assertEqual(outcomes(loaded + entry + returned + loaded + poured), {"emptied without throwing": 1})
        with self.assertRaisesRegex(ValueError, "loaded"):
            outcomes(entry + loaded)

    def test_dawn_start_is_running_when_the_pine_ignites(self):
        running = opening().replace("speed=0", "speed=1")
        self.assertEqual(clock(running, prepared=True)[0], 49)
        with self.assertRaises(ValueError):
            clock(opening(), prepared=True)

    def test_prepared_pond_needs_both_water_and_footing_before_the_call(self):
        with redirect_stdout(StringIO()):
            check_bank("BELL_BANK depth=0.88 banks=4", "path", .88)
            check_bank("BELL_BANK depth=0 banks=0", "path-empty", 0)
        for line, depth in [("BELL_BANK depth=0 banks=4", .88), ("BELL_BANK depth=0.88 banks=0", .88),
                            ("BELL_BANK depth=0.88 banks=4", 0), ("", .88)]:
            with self.assertRaises(ValueError):
                check_bank(line, "path", depth)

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
        current = log.replace("Workplaces allowing brigade duty in this district", "Participating workplaces in district")
        current = current.replace("A volunteer is collecting water", "Fetching 2 · Delivering 1 · Returning 0")
        self.assertIn("Fetching 2", current)
        compact = current.replace("Fetching 2 · Delivering 1 · Returning 0", "2 fetching · 1 delivering")
        with redirect_stdout(StringIO()):
            check_call(compact, 13, rows, [])
        with redirect_stdout(StringIO()):
            check_call(current, 13, rows, [])
            counts = current.replace("Participating workplaces in district · 13", "Brigade workplaces · 13 opted in · 9 staffed")
            check_call(counts, 13, rows, [])
        with self.assertRaises(ValueError):
            check_call(counts.replace("9 staffed", "14 staffed"), 13, rows, [])
        with self.assertRaises(ValueError):
            check_call(current.replace("Fetching 2", "Fetching 0"), 13, rows, [])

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
            # Both workers are near two flames. Only one still has fuel.
            flash = 1 << 13
            (folder/"fire-cells.bin").write_bytes(
                TICK.pack(PINE.hit) + INDEX.pack(0) + CELL.pack(flash | 1) +
                INDEX.pack(1) + CELL.pack(flash) + INDEX.pack(-1))
            check_returns(folder, log, rows)
            self.assertEqual(report.getvalue().count("(0, True, 1)"), 2)
            with self.assertRaises(ValueError):
                check_returns(folder, log, rows[::-1])

    def test_reach_respects_height_and_diagonal_distance(self):
        cell = 4 + 50 * 12 + 2500 * 7
        self.assertTrue(in_reach((2.25, 12.5, 5), cell))
        self.assertFalse(in_reach((2.25, 12.0, 5), cell))
        self.assertFalse(in_reach((4.5, 12.5, 4), cell))
        self.assertTrue(in_reach((4.5, 12.5, 4.75), cell))
        self.assertFalse(in_reach((4.5, 12.5, 4.74), cell))
        self.assertFalse(in_reach((float("nan"), 12.5, 8), cell))

    def test_a_volunteer_can_pour_over_an_edge_but_not_through_their_own_floor(self):
        cell = 4 + 50 * 12 + 2500 * 7
        self.assertTrue(in_reach((4.5, 12.5, 7.25), cell))
        self.assertFalse(in_reach((4.01, 12.99, 7.26), cell))
        self.assertTrue(in_reach((3.99, 12.99, 8), cell))
        self.assertTrue(in_reach((4.5, 13.5, 31), cell))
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
