from unittest import TestCase

from runoff import AREA, POOLS, Clock, check_clock, water


class RunoffTest(TestCase):
    def measure(self, first=.06, neighbor=.02, separate=.12, below=0):
        # Each half-tile of water only contains half its concentration in volume.
        columns = ["0"] * (2 * AREA)
        for i, concentration in zip(POOLS, (first, neighbor, separate)):
            columns[i] = f"1:{below}:0:2:1"
            columns[AREA + i] = f".5:{concentration}:0:14:.5"
        return water({"WaterMapNew": {"WaterColumns": {"Array": " ".join(columns)}}}, 6)

    def test_flow_between_neighbors_keeps_both_doses_in_their_own_pools(self):
        self.assertEqual(self.measure(first=.04, neighbor=.04), [.02, .02, .06])
        with self.assertRaisesRegex(ValueError, "connected pool"):
            self.measure(first=.04, separate=.14)
        with self.assertRaisesRegex(ValueError, "No flow"):
            self.measure(first=.08, neighbor=0)
        with self.assertRaisesRegex(ValueError, "separate pool"):
            self.measure(separate=.24)
        with self.assertRaisesRegex(ValueError, "underground"):
            self.measure(below=.02)

    def test_saved_remainder_places_first_completion_on_second_update(self):
        start = Clock(553, 2_000_000, 165939)
        next_step = Clock(554, 4_000_000, 165941)
        end = Clock(555, 0, 165942)
        events = [(2, 554), (3, 555)]
        check_clock(start, [next_step, end], events)
        for changed in (events[1:], events + events[-1:], [(1, 554), (3, 555)]):
            with self.subTest(events=changed), self.assertRaisesRegex(ValueError, "fire completion"):
                check_clock(start, [next_step, end], changed)
        with self.assertRaisesRegex(ValueError, "clock drifted"):
            check_clock(start, [next_step._replace(phase=0), end], events)
