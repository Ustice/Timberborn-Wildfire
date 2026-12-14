import unittest

from bell_watch import check_call, clock


def opening():
    return "".join(f"BELL_CLOCK age={age} update={49 + round(age * 5 / 3)} speed={int(age > 0)}\n"
                   for age in range(101))


class BellWatchTests(unittest.TestCase):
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
