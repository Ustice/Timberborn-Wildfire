from pathlib import Path
from tempfile import TemporaryDirectory
from unittest import TestCase

from check import check_receiving_bell


class ReceivingBellTest(TestCase):
    def test_follow_the_same_runner_and_clear_the_pin_after_deposit(self):
        with TemporaryDirectory() as root:
            folder = Path(root)
            for name in ("incoming", "bell-incoming.png", "bell-stored.png"):
                (folder / name).touch()
            log = folder / "game.log"
            trip = ("BELL pin=incoming model=True full=1 empty=0 visible=1\n"
                    "BELL receiving stored=False actor=runner\n")
            deposit = ("BELL pin=stored model=True full=0 empty=0 visible=0\n"
                       "BELL receiving stored=True actor=runner\n")
            log.write_text(trip)
            check_receiving_bell(folder, "runner", replacement=True)
            log.write_text(trip + deposit)
            check_receiving_bell(folder, "runner")
            for invalid in (trip, trip + deposit.replace("runner", "other"),
                            trip + deposit.replace("visible=0", "visible=1"),
                            trip.replace("visible=1", "visible=0") + deposit):
                log.write_text(invalid)
                with self.assertRaisesRegex(ValueError, "Wrong receiving bell"):
                    check_receiving_bell(folder, "runner")
