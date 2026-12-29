"""Iron Teeth reload clocks and final incident sampling at dawn."""
import unittest
from pathlib import Path
from tempfile import TemporaryDirectory
from types import SimpleNamespace
from unittest.mock import patch

import ironfire


class RestartTest(unittest.TestCase):
    def test_only_native_progress_can_reopen_one_update_early(self):
        prior = SimpleNamespace(day=216, date=(11, 20), drought=True, time=216 * 768 + 145,
                                tick=609, phase=0, seed=ironfire.SEED, cells=(2, 1), air=(1, 0),
                                water=14, stock=(4, 2), beavers=(20, 0))
        opening = vars(prior) | {"time": prior.time - 1}
        ironfire.check_restart(prior, SimpleNamespace(**opening))
        ironfire.check_restart(prior, prior)
        for change in (dict(time=prior.time - 2), dict(time=prior.time + 1), dict(date=(11, 19)),
                       dict(drought=False), dict(seed=1), dict(tick=608), dict(phase=2_000_000),
                       dict(cells=(1, 2)), dict(air=(0, 1)), dict(water=13), dict(stock=(3, 3)),
                       dict(beavers=(19, 1))):
            with self.subTest(change=change), self.assertRaises(ValueError):
                ironfire.check_restart(prior, SimpleNamespace(**(opening | change)))


class DawnTraceTest(unittest.TestCase):
    def audit(self, *, trace=True, final=601, ash=0, early=False, updates=2):
        def sample(tick, amount=0):
            return f"INCIDENT tick={tick} flames=0 heat=0 smoke=0 ash={amount} first_cell=-1\n"

        def reading(path, width):
            end = path.name == "end.timber"
            return SimpleNamespace(seed=ironfire.SEED, tick=601 if end else 600,
                                   phase=(updates * 3 - 5) * 2_000_000 if end else 0,
                                   time=217 * 768 - (0 if end else updates),
                                   cells=[0, 0], air=[0, 0], water=1, beavers=1)

        with TemporaryDirectory() as tmp, patch.multiple(ironfire, OAK=0, PINE=1, Reading=reading):
            folder = Path(tmp)
            (folder / "incident").write_text("600")
            if trace:
                (folder / "fire-cells.bin").touch()
            dawn = "SEASON end day=217 fraction=0 hazard=False revision=1\n"
            extra = sample(final, ash) if final else ""
            (folder / "game.log").write_text(
                "wildfire_owned_runtime_initialized origin=saved_world ready\n" + sample(600)
                + "wildfire_timberborn_runtime_dispatched game_update_id=2 tick=601 delta_count=0\n"
                + (extra + dawn if early else dawn + extra) + "SEASON finished day=217\n")
            _, frames = ironfire.audit_day(folder, folder / "prior.timber", 216, 3, 600, 600)
            return list(frames)

    def test_flush_on_last_dispatch_matches_the_saved_field(self):
        self.assertEqual(self.audit(), [600, 601])
        with self.assertRaisesRegex(ValueError, "disagrees"):
            self.audit(ash=1)

    def test_only_a_trace_may_flush_and_only_at_dawn(self):
        for options in (dict(trace=False), dict(early=True), dict(final=602)):
            with self.subTest(options=options), self.assertRaisesRegex(ValueError, "frame|before dawn"):
                self.audit(**options)

    def test_older_observers_stop_before_the_last_dispatch(self):
        self.assertEqual(self.audit(final=None), [600])

    def test_no_new_dispatch_at_dawn_needs_no_extra_sample(self):
        self.assertEqual(self.audit(early=True, updates=3), [600, 601])
