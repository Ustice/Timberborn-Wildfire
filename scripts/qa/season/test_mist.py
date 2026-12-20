from unittest import TestCase

from mist import passages, repeated
from traffic import require_paths


class MistTest(TestCase):
    def plume(self, budget=1):
        lines = ["MIST line=(28, 27, 3) along=(-1, 0, 0)"]
        for i in range(25):
            # The easternmost tile is hazardous just after the first pulse.
            road = "3,0,0,0,0,0" if i == 1 else "0,0,0,0,0,0"
            bands = [3, 3, 3, 2, 2, 2][i // 2] if i < 12 and i % 2 == 0 else 0
            dose = 17 if bands else 0
            lines.append(f"MIST sample={i} revision={i+5} completed={i} present=True water={3 - (i >= 2)*budget} "
                         f"dose={dose} bands={bands} smoke={int(i == 1)} ash={3 + (i >= 2)} road={road}")
        return "\n".join(lines + [f"MIST repeated budget={budget} massSteps=1 ash=4 remaining={3-budget}"])

    def test_allow_natural_fallout_and_count_both_directions(self):
        for budget in (0, 1):
            self.assertEqual(repeated(self.plume(budget), budget, 24),
                             dict(mask=17, water=budget, initial=3, peak=4, final=4, smoke=1,
                                  blocked=1, west=18, east=19))

    def test_fail_on_unmatched_input_or_missing_treatment(self):
        for before, after, message in [("revision=8 ", "revision=9 ", "Skipped"),
                                       ("dose=17 ", "dose=7 ", "dose"),
                                       ("bands=2 ", "bands=3 ", "bands"),
                                       ("completed=8 ", "completed=9 ", "fire steps"),
                                       ("present=True", "present=False", "Operator"),
                                       ("water=3", "water=2", "water"),
                                       ("massSteps=1", "massSteps=9", "totals")]:
            with self.assertRaisesRegex(ValueError, message):
                repeated(self.plume().replace(before, after, 1), 1, 24)

    def test_observed_trips_exclude_the_opening_reading_and_require_every_tile(self):
        east = [23, 24, 25, 25, 26, 27, 28]
        rows = []
        for tick in range(25):
            for actor, trip in enumerate([[None] + east, east, [28, 27, 26, 24, 23]]):
                x = trip[tick] if tick < len(trip) else None
                tile = f"{x},27,3" if x else "-"
                site = "TaintedSmoke" if tick <= 1 else "Clear"
                rows.append(f"{tick}\t{actor}\t{tile}\t{site}")
        ticks = list(range(1, 25))
        self.assertEqual(passages(rows, ticks), dict(east=1, west=0, roadSamples=17, roadExposed=3,
                                                   spans=dict(east=1, west=0)))
        with self.assertRaisesRegex(ValueError, "Missing mist ticks"):
            passages(rows, ticks[1:])
        with self.assertRaisesRegex(ValueError, "Traffic missing"):
            passages(rows[:-3], ticks)

    def test_spans_need_interior_samples_and_reset_on_turns_and_level_changes(self):
        trips = [
            [21, 24, 24, 27, 29, 28, 26, 23],  # Skips some tiles in each direction.
            [22, 29],                         # No interior sample.
            [23, 26, 24, 28],                 # Turns back inside.
            [23, 25, "26,27,4", 27, 28],      # Different height.
            [23, 24, "25,28,3", 27, 29],      # Parallel street.
            [23, 25, "-", 26, 29],            # Went indoors.
        ]
        rows = []
        for tick in range(24):
            for actor, trip in enumerate(trips):
                x = trip[tick] if tick < len(trip) else "-"
                tile = f"{x},27,3" if isinstance(x, int) else x
                rows.append(f"{tick}\t{actor}\t{tile}\tClear")
        result = passages(rows, list(range(24)))
        self.assertEqual(result["spans"], dict(east=1, west=1))
        self.assertEqual((result["east"], result["west"]), (0, 0))

    def test_street_needs_both_ends_connected_at_the_same_level(self):
        def path(x, z=3):
            coords = {"X": x, "Y": 27, "Z": z}
            return {"Template": "Path", "Components": {"BlockObject": {"Coordinates": coords}}}
        street = [(x, 27, 3) for x in range(19, 29)]
        entities = [path(x) for x in range(19, 29) if x != 20]
        with self.assertRaisesRegex(ValueError, "Missing street tiles"):
            require_paths(entities + [path(20, 2)], street)
        require_paths(entities + [path(20)], street)
