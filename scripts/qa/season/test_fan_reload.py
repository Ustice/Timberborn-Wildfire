from collections import defaultdict
from types import SimpleNamespace
from unittest import TestCase

from fan_reload import END, PULSE, Trace, compare_steps, saved_street, street


class FanReloadTest(TestCase):
    def setUp(self):
        self.ticks = list(range(568, 568 + END + 1))
        self.log = [
            f"FAN circuit={i} credit=292 signal=1\n"
            f"LINE tick={tick} levels=17\n"
            f"FAN fire={i} burning=3\n"
            f"FAN sample={i} tick={tick} revision={i} power={573 if i < 25 else 0} angle=12 "
            "reach=5 emitted=0 near=3 downstream=0 outlet=0,0 road=2,1,0,0"
            for i, tick in enumerate(self.ticks)
        ]
        self.before = self.trace(0)

    def trace(self, start):
        ticks = self.ticks[start:]
        rows = street("\n".join(self.log[start:]), start, ticks)
        return Trace([(2 * (i + 1), t) for i, t in enumerate(ticks)], dict.fromkeys(ticks, 1), rows)

    def compare(self):
        compare_steps(self.before, self.trace(PULSE + 1), self.ticks[PULSE])

    def test_local_counters_can_restart_but_smoke_cannot_move_between_adjacent_cells(self):
        self.log[10] = self.log[10].replace("revision=10", "revision=2").replace("angle=12", "angle=1")
        self.compare()
        self.log[10] = self.log[10].replace("levels=17", "levels=10")
        with self.assertRaisesRegex(ValueError, "levels"):
            self.compare()

    def test_missing_or_duplicate_circuit_reading_fails_even_with_a_complete_street_trace(self):
        self.log[10] = self.log[10].replace("circuit=10", "circuit=9")
        with self.assertRaisesRegex(ValueError, "out of order"):
            self.compare()
        self.log[10] = self.log[10].split("\n", 1)[1]
        with self.assertRaisesRegex(ValueError, "Missing"):
            self.compare()

    def test_matching_final_credit_does_not_excuse_a_missed_stroke_or_new_exposure(self):
        for field in ("credit", "power", "outlet", "burning"):
            after = self.trace(PULSE + 1)
            after.rows[1][field] = 0
            with self.assertRaisesRegex(ValueError, field):
                compare_steps(self.before, after, self.ticks[PULSE])

    def test_clock_and_wind_must_match_even_if_every_air_sample_matches(self):
        after = self.trace(PULSE + 1)
        after.steps[0] = (1, after.steps[0][1])
        with self.assertRaisesRegex(ValueError, "timing"):
            compare_steps(self.before, after, self.ticks[PULSE])
        after = self.trace(PULSE + 1)
        after.wind[self.ticks[-1]] = 0
        with self.assertRaisesRegex(ValueError, "Wind"):
            compare_steps(self.before, after, self.ticks[PULSE])


class SavedStreetTest(TestCase):
    def setUp(self):
        def index(x, y, z=16):
            return x + 128 * (y + 128 * z)

        self.field = SimpleNamespace(tick=576, cells=defaultdict(int), air=defaultdict(int))
        cells, air = self.field.cells, self.field.air
        cells[index(68, 58)] = 2 | (15 << 4) | (3 << 13)
        air[index(68, 58)] = 5 << 3
        # Equal risk at different heights keeps the heat at the feet.
        cells[index(69, 58)] = 2 << 4
        air[index(69, 58, 17)] = 3 << 3
        cells[index(72, 58)] = 1 << 13
        # In the same cell smoke wins. Even thin tainted smoke is dangerous.
        cells[index(70, 59, 17)] = 2 << 4
        air[index(70, 59, 17)] = 3 << 3
        air[index(70, 60)] = (1 << 3) | (5 << 6)
        self.row = dict(tick=576, source=[68, 58, 16], fuel=2, burning=3, water=0, heat=15, gas=5,
                        reach=5, grade=0, levels=3 << 6, road=[2, 0, 0, 4], outlet=[2, 3], hot=2, smoky=2)
        saved_street(self.field, self.row)

    def test_matching_totals_do_not_locate_a_safe_crossing(self):
        for change in (dict(road=[0, 2, 0, 4]), dict(outlet=[3, 2]), dict(hot=1, smoky=3),
                       dict(grade=5), dict(levels=3 << 9)):
            with self.subTest(change=change), self.assertRaises(ValueError):
                saved_street(self.field, self.row | change)

    def test_warehouse_state_is_bound_to_the_saved_field(self):
        for key in ("tick", "fuel", "burning", "water", "heat", "gas"):
            with self.subTest(key=key), self.assertRaises(ValueError):
                saved_street(self.field, self.row | {key: self.row[key] + 1})
