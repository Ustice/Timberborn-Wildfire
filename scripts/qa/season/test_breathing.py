import unittest
from pathlib import Path
from tempfile import TemporaryDirectory
from uuid import UUID

from breathing import check_decay, check_recoveries, check_warnings, check_worker, report_updates


class WorkerSpeedTests(unittest.TestCase):
    def test_timing_report_joins_stage_costs_to_the_complete_burn(self):
        log = "\n".join(f"wildfire_timberborn_dispatch_completed tick={t} elapsed_ms=1\n"
                        f"INCIDENT tick={t} flames=1\n"
                        f"wildfire_stage_cost tick={t} capture_us=30 reread_us=10" for t in range(523, 983))
        with TemporaryDirectory() as temp:
            trial = Path(temp)
            (trial / "frames.tsv").write_text(
                "frequency\t1000\n1\t0\t0\t0\t0\n2\t5\t1\t0\t0\n3\t500\t460\t0\t0\n")
            report_updates(trial, log)
            with self.assertRaisesRegex(ValueError, "Incomplete wildfire_stage_cost"):
                report_updates(trial, log.rsplit("\n", 1)[0])

    def test_only_choking_interrupts_a_fresh_fire_and_needs_its_own_binding(self):
        def event(tick, sent):
            return ("wildfire_timberborn_player_fire_alert_updated wildfire_timberborn_world_consequence_feedback_updated "
                    f"tick={tick} classes=beaverdangerdeath source_events=1 notification_sent={sent} "
                    'presentation_failures=0 focus_cell_index=13 message="smoke warning"')
        binding = "wildfire_timberborn_player_fire_alert_focus_ready cell_index=13"
        log = "\n".join([event(600, "false"), binding, event(606, "true")])
        check_warnings(log, 13)
        for invalid in (log.replace(binding, ""), log.replace("false", "true"),
                        log.replace("source_events=1", "source_events=2"), log.replace("cell_index=13", "cell_index=14"),
                        log + "\n" + event(609, "false"), binding + "\n" + log.replace(binding, "")):
            with self.subTest(log=invalid), self.assertRaises(ValueError):
                check_warnings(invalid, 13)

    def test_choking_restart_restores_the_bonus_before_the_first_tick(self):
        actor = UUID(int=2)
        def replay(gap):
            event = ("wildfire_timberborn_beaver_field_behavior_dispatched "
                     "smoke_choking_slowdowns_applied=1 smoke_choking_slowdowns_recovered=")
            lines = []
            for i in range(192):
                if i == 3:
                    lines.append(event + "0 tick=609")
                if i == 70:
                    lines.append(event + "1 tick=650")
                speed = .3 if gap <= i < 70 else 1.2
                lines.append(f"SMOKE_TICK id={actor} elapsed={i} worker={speed} bonus={speed}")
            return "\n".join(lines)

        log = replay(0)
        player = log.replace("wildfire_timberborn_beaver_field_behavior_dispatched ", "SMOKE_STEP ")
        for variant in (log, player, log.replace("worker=0.3", "worker=1", 1)):
            self.assertEqual(check_worker(variant, actor, resumed=True)[-1], (1.2, 122))
        for broken in (replay(3), replay(1), log.replace("tick=609", "tick=608"),
                       player.replace("tick=609", "tick=608"), player.replace("bonus=0.3", "bonus=1.2", 1)):
            with self.assertRaises(ValueError):
                check_worker(broken, actor, resumed=True)

    def test_independent_ticks_follow_one_resident_and_recover(self):
        actor = UUID(int=1)
        speeds = [.6] * 10 + [.300000012] * 77 + [1.2] * 3 + [.3] * 5 + [1.2] * 97
        events = {0: "CoughingWorkSlowdown", 10: "ChokingWorkSlowdown", 87: "Recovered",
                  90: "ChokingWorkSlowdown", 95: "Recovered"}
        lines = []
        for i, (worker, bonus) in enumerate(zip([1.2] + speeds, speeds)):
            if i in events:
                lines.append(f"wildfire_smoke_speed action={events[i]}")
            lines.append(f"SMOKE_TICK id={actor} elapsed={i} worker={worker} bonus={bonus}")
        log = "\n".join(lines)
        self.assertEqual(check_worker(log, actor), [(1.2, 1), (.6, 10), (.3, 77), (1.2, 3), (.3, 5), (1.2, 96)])
        unrelated = f"wildfire_smoke_speed action=Recovered id={UUID(int=2)}"
        extra = log.replace("action=ChokingWorkSlowdown", "action=ChokingWorkSlowdown\n" + unrelated)
        self.assertEqual(check_worker(extra, actor), check_worker(log, actor))
        for broken in (log.replace("action=Recovered", "action=ChokingWorkSlowdown", 1),
                       log.replace("worker=0.6", "worker=1.2"), log.replace("bonus=1.2", "bonus=0.3"),
                       log.replace(str(actor), str(UUID(int=2)), 1), log.replace("elapsed=6 ", "elapsed=5 ")):
            with self.assertRaises(ValueError):
                check_worker(broken, actor)


    def test_overlapping_smoke_recoveries_are_personal(self):
        first, other = UUID(int=1), UUID(int=2)
        events = [(first, "CoughingWorkSlowdown"), (first, "ChokingWorkSlowdown"),
                  (other, "CoughingWorkSlowdown"), (other, "Recovered"), (first, "Recovered")]
        log = "\n".join(f"wildfire_smoke_speed action={action} id={actor}" for actor, action in events)
        final = {"smoke_coughing_slowdowns_recovered": "1", "smoke_choking_slowdowns_recovered": "1"}
        check_recoveries(log, final)
        with self.assertRaisesRegex(ValueError, "Unmatched"):
            check_recoveries(log + f"\nwildfire_smoke_speed action=Recovered id={other}", final)
        with self.assertRaisesRegex(ValueError, "still active"):
            check_recoveries(log.rsplit("\n", 1)[0], final)

    def test_dose_can_outlast_the_speed_penalty_but_must_decay(self):
        prior = (2, 4, 828, 39, 0, 0)
        check_decay(prior, (2, 4, 828, 4, 0, 0), 35)
        check_decay(prior, (2, 4, 828, 0, 0, 0), 40)
        for bad in [(2, 4, 828, 5, 0, 0), (2, 4, 828, 4, 1, 0), (2, 4, 829, 4, 0, 0)]:
            with self.assertRaises(ValueError):
                check_decay(prior, bad, 35)
