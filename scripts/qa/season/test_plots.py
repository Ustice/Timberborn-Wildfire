import unittest

from plots import SITES, changes, check_panel


class PlotHistoryTest(unittest.TestCase):
    def test_reports_distinguish_available_stock_from_a_trip_in_progress(self):
        rows = ["PLOT_PANEL Marked plots 4 · Need ash 4 · On the way 0 / Fertile ash available in district storage 1"]
        rows.extend(f"PLOT_PANEL Marked plots 4 · Need ash {n} · On the way 1 / No free fertile ash" for n in (3, 2, 1, 0))
        rows.append("PLOT_PANEL Marked plots 4 · Need ash 0 · On the way 0 / Fertile ash available in district storage 0")
        log = "\n".join(rows)
        events = {cell: [(i, False, "growing", 1)] for i, cell in enumerate(SITES, 1)}
        check_panel(log, True, events)
        check_panel("", False, {})
        for broken in (log.replace("way 1", "way 0"), log.replace("ash 2", "ash 3"),
                       log.replace("plots 4", "plots 3"), log.replace("storage 1", "storage 0"),
                       log.replace("way 1", "way 2"), "\n".join(rows[:-1])):
            with self.assertRaises(ValueError):
                check_panel(broken, True, events)
        with self.assertRaises(ValueError):
            check_panel(log, False, {})

        renewed = log + "\nPLOT_PANEL Plots 4 · Need ash 1 · Incoming 0 / No free fertile ash"
        with self.assertRaises(ValueError):
            check_panel(renewed, True, events)
        events[max(SITES)] = [(5, True, "ripe", 0), (6, True, "gone", 0)]
        check_panel(renewed, True, events)
        with self.assertRaises(ValueError):
            check_panel(log, True, events)

    def test_one_receipt_per_plot_then_ripeness_before_removal(self):
        lines = []
        for tick, pending, stage in [(0, True, "growing"), (21, False, "growing"),
                                      (163, False, "ripe"), (173, False, "gone")]:
            for cell in SITES:
                lines.append(f"PLOT cell={cell} day=219 time={tick / 768} revision={(2 + 3*tick)//5} "
                             f"pending={pending} stage={stage} ash={int(not pending)}")
        log = "\n".join(lines)
        self.assertEqual(len(changes(log, True)), 4)
        last = lines[-1].replace("ash=1", "ash=0")
        with self.assertRaises(ValueError):
            changes(log + "\n" + last, True)
        for broken in (log.replace("revision=13 ", "revision=14 ", 1),
                       log.replace("ash=1", "ash=0", 1),
                       log.replace("ripe ash=1", "ripe ash=0", 1),
                       log.replace("stage=ripe", "stage=gone", 1),
                       log.replace("pending=False stage=ripe", "pending=True stage=ripe", 1),
                       log.replace("cell=271425", "cell=0"),
                       log + "\n" + lines[-1]):
            with self.assertRaises(ValueError):
                changes(broken, True)

    def test_dose_after_harvest_requires_a_new_crop_at_the_same_site(self):
        cell = max(SITES)
        rows = [f"PLOT cell={site} day=219 time=0 revision=0 pending=True stage=growing ash=0" for site in SITES]
        for tick, stage in [(5, "ripe"), (10, "gone"), (15, "gone")]:
            rows.append(f"PLOT cell={cell} day=219 time={tick / 768} revision={tick * 3 // 5} "
                        f"pending={tick != 15} stage={stage} ash={int(tick == 15)}")
        log = "\n".join(rows)
        changes(log, True, {cell})
        for other in (set(), {min(SITES)}):
            with self.assertRaisesRegex(ValueError, "Late dose"):
                changes(log, True, other)
        with self.assertRaisesRegex(ValueError, "Late dose"):
            changes("\n".join(rows[:-2] + rows[-1:]), True, {cell})
