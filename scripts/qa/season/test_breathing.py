import unittest
from uuid import UUID

from breathing import check_worker


class WorkerSpeedTests(unittest.TestCase):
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
        for variant in (log, log.replace("worker=0.3", "worker=1", 1)):
            self.assertEqual(check_worker(variant, actor, resumed=True)[-1], (1.2, 122))
        for broken in (replay(3), replay(1), log.replace("tick=609", "tick=608")):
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
        for broken in (log.replace("action=Recovered", "action=ChokingWorkSlowdown", 1),
                       log.replace("worker=0.6", "worker=1.2"), log.replace("bonus=1.2", "bonus=0.3"),
                       log.replace(str(actor), str(UUID(int=2)), 1), log.replace("elapsed=6 ", "elapsed=5 ")):
            with self.assertRaises(ValueError):
                check_worker(broken, actor)
