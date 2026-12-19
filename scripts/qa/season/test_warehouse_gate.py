from unittest import TestCase

from gate_restart import check_signal
from warehouse_gate import check_flow, command


class GateTest(TestCase):
    def setUp(self):
        self.peaks = [0, 6, 9, 1]
        self.rows = [dict(step=i, heat=heat, threshold=6, signal="On" if high else "Off",
                          wired="True", input=str(high), height=1, pond=pond, outlet=outlet,
                          road=road, paper=paper, wet=str(paper > 0))
                     for i, (heat, high, pond, outlet, road, paper) in enumerate([
                         (0, False, 0, 0, 0, 0), (6, True, .899, 0, 0, 0),
                         (6, True, .5, .32, .02, 0), (1, False, .04, 0, .04, .01)])]

    def test_water_can_arrive_after_alarm_clears(self):
        self.assertEqual(check_flow(self.rows, "paper-gate", self.peaks),
                         (1, {"outlet": 2, "road": 2, "paper": 3}))

    def test_shallow_pond_must_be_charged_and_never_reach_the_outlet(self):
        for row, depth in zip(self.rows, (0, .05, .025, 0)):
            row.update(pond=depth, outlet=0, road=0, paper=0, wet="False")
        self.assertEqual(check_flow(self.rows, "paper-trickle", self.peaks), (1, {}))
        self.rows[2]["outlet"] = .001
        with self.assertRaisesRegex(ValueError, "disappear in place"):
            check_flow(self.rows, "paper-trickle", self.peaks)

    def test_small_release_rejects_full_reservoir(self):
        with self.assertRaisesRegex(ValueError, "Unexpected water depth"):
            check_flow(self.rows, "paper-unit", self.peaks)
        self.rows[1]["pond"] = .2
        self.rows[2].update(pond=.1, outlet=.05)
        with self.assertRaisesRegex(ValueError, "stop at the road"):
            check_flow(self.rows, "paper-unit", self.peaks)
        self.rows[3].update(paper=0, wet="False")
        self.assertEqual(check_flow(self.rows, "paper-unit", self.peaks)[1], {"outlet": 2, "road": 2})

    def test_open_command_does_not_prove_flow(self):
        self.rows[2]["outlet"] = 0
        with self.assertRaisesRegex(ValueError, "No release"):
            check_flow(self.rows, "paper-gate", self.peaks)

    def test_disconnected_output_cannot_drive_input(self):
        for row in self.rows:
            row["wired"] = "False"
        with self.assertRaisesRegex(ValueError, "Gate input"):
            check_flow(self.rows, "paper-closed", self.peaks)

    def test_signal_must_come_from_local_heat(self):
        self.peaks[1] = 5
        with self.assertRaisesRegex(ValueError, "exposed field"):
            check_flow(self.rows, "paper-gate", self.peaks)

    def test_reject_missing_observation(self):
        del self.rows[2]
        with self.assertRaisesRegex(ValueError, "Incomplete"):
            check_flow(self.rows, "paper-gate", self.peaks)

    def test_transient_drop_on_reopen_fails_even_if_water_reaches_paper(self):
        opening = dict(self.rows[2], step=0)
        check_signal([opening, self.rows[3]], self.rows, 2)
        opening["input"] = "False"
        with self.assertRaisesRegex(ValueError, "Lost the wave"):
            check_signal([opening, self.rows[3]], self.rows, 2)

    def test_release_must_reach_the_entrance(self):
        self.rows[3].update(paper=0, wet="False")
        with self.assertRaisesRegex(ValueError, "missed warehouse"):
            check_flow(self.rows, "paper-gate", self.peaks)

    def test_manual_release_requires_one_command_and_no_early_flow(self):
        mode = "paper-open-9"
        log = "WAREHOUSE_OPEN after=9 seconds=2.8\n"
        for invalid in ("", log * 2, log.replace("after=9", "after=8")):
            with self.subTest(invalid=invalid), self.assertRaises(ValueError):
                command(invalid, mode)
        opened = command(log, mode)
        # Hold the disconnected gate shut for eight more observations.
        rows = [self.rows[0]] + [self.rows[1]] * 9 + self.rows[2:]
        rows = [dict(row, wired="False", input="False", step=i, height=int(i <= 9))
                for i, row in enumerate(rows)]
        peaks = [int(row["heat"]) for row in rows]
        self.assertEqual(check_flow(rows, mode, peaks, opened), (1, {"outlet": 10, "road": 10, "paper": 11}))
        rows[9]["outlet"] = .05
        with self.assertRaisesRegex(ValueError, "No release"):
            check_flow(rows, mode, peaks, opened)
        rows[9].update(outlet=0, height=0)
        with self.assertRaisesRegex(ValueError, "Gate input"):
            check_flow(rows, mode, peaks, opened)

    def test_no_flow_in_control_even_when_alarm_is_on(self):
        for row in self.rows:
            row.update(wired="False", input="False")
        with self.assertRaisesRegex(ValueError, "Unwired gate leaked"):
            check_flow(self.rows, "paper-closed", self.peaks)
