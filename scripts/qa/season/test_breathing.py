import unittest
from uuid import UUID

from breathing import check_worker


class WorkerSpeedTests(unittest.TestCase):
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
