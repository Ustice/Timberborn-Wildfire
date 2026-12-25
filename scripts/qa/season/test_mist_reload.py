from copy import deepcopy
from types import SimpleNamespace
from unittest import TestCase

from mist_reload import quiet_street, shift_street

AREA = 50 * 50
EAST = 28 + 50 * 27 + AREA * 3
CLEAR = "0,0,0,0,0,0"


class ReloadedStreetTest(TestCase):
    def setUp(self):
        cells = [0] * (AREA * 5)
        air = cells.copy()
        cells[EAST] = 2 << 10
        cells[EAST + AREA - 5] = 1 << 10
        air[EAST] = 1 << 9 | 5 << 12
        self.end = SimpleNamespace(air=air, cells=cells)
        self.start = deepcopy(self.end)
        self.start.air[EAST + AREA - 5] = 1 << 3 | 5 << 6
        self.rows = [dict(ash="1", wet="3", foot="0", smoke="0", sources="0", present="True",
                          dose="0", bands="0", road=CLEAR, revision=str(i), completed=str(i)) for i in range(3)]
        self.rows[0].update(smoke="1", road="0,0,0,0,0,3")

    def test_the_last_band_keeps_its_own_path_unsafe_until_it_disperses(self):
        quiet_street(self.rows, self.start, self.end)
        for i, edit in [(0, dict(road="3,0,0,0,0,0")), (1, dict(road="0,0,0,0,0,3")),
                        (1, dict(ash="2")), (1, dict(foot="1")), (1, dict(wet="4")),
                        (1, dict(present="False")), (2, dict(dose="1")), (2, dict(revision="1"))]:
            with self.subTest(i=i, edit=edit), self.assertRaises(ValueError):
                rows = deepcopy(self.rows)
                rows[i].update(edit)
                quiet_street(rows, self.start, self.end)

    def test_a_moved_pile_or_wet_tile_can_keep_the_same_street_total(self):
        for name in ("cells", "air"):
            with self.subTest(name=name), self.assertRaises(ValueError):
                end = deepcopy(self.end)
                field = getattr(end, name)
                field[EAST], field[EAST-1] = field[EAST-1], field[EAST]
                quiet_street(self.rows, self.start, end)

    def test_old_recordings_without_road_observations_still_check_saved_ash(self):
        rows = [{k: v for k, v in row.items() if k not in ("road", "revision", "completed", "bands", "dose")}
                for row in self.rows]
        quiet_street(rows, self.start, self.end, legacy=True)
        with self.assertRaises(ValueError):
            quiet_street(rows, self.start, self.end)
        self.end.air[EAST] = 1 << 9
        with self.assertRaises(ValueError):
            quiet_street(rows, self.start, self.end, legacy=True)

    def test_a_shift_pulse_can_change_piles_but_cannot_hide_hazardous_smoke(self):
        self.start.air[EAST + AREA - 5] = 0
        self.end.air[EAST] += 1 << 9
        self.rows[0].update(smoke="0", road=CLEAR)
        self.rows[1].update(smoke="12", road="3,3,3,3,3,3")
        self.rows[2].update(ash="2")
        shift_street(self.rows, self.start, self.end)
        for i, edit in [(1, dict(road=CLEAR)), (1, dict(road="3,3,3,3,3,0")),
                        (2, dict(road="0,0,0,3,0,0")), (2, dict(ash="1"))]:
            with self.subTest(edit=edit), self.assertRaises(ValueError):
                rows = deepcopy(self.rows)
                rows[i].update(edit)
                shift_street(rows, self.start, self.end)
