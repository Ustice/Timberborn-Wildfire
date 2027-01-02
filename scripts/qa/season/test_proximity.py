import unittest

from check import read_beavers
from proximity import classify, positions


class ProximityTests(unittest.TestCase):
    def test_living_population_excludes_bodies_without_rewriting_legacy_traces(self):
        entities = [
            dict(Template="BeaverAdult", Components=dict(Character=dict(Alive=False, Position=7))),
            dict(Template="BeaverChild", Components=dict(Character=dict(Alive=True, Position=8))),
            dict(Template="BeaverAdult", Components=dict(Character=dict(Alive=True, Position=9))),
            dict(Template="BeaverAdult", Components=dict(Character=dict(Alive=True, Position=10))),
            dict(Template="Bot", Components={}),
        ]
        population, residents = read_beavers(entities)
        self.assertEqual((2, 1), population)
        self.assertEqual([7, 8, 9, 10], list(positions(residents, {})))
        self.assertEqual([8, 9, 10], list(positions(residents, {"living_only": "true"})))

    def test_missing_or_non_boolean_life_state_cannot_establish_population(self):
        for character in ({}, dict(Alive=1), dict(Alive="false")):
            with self.subTest(character=character), self.assertRaisesRegex(ValueError, "life state"):
                read_beavers([dict(Template="BeaverAdult", Components=dict(Character=character))])
        with self.assertRaises(ValueError):
            list(positions([dict(Position=7)], {"living_only": "true"}))

    def sample(self, *burning):
        cells = [15 << 4] * 27
        for index in burning:
            cells[index] |= 1 << 13
        return classify(cells, 3, dict(X=.9, Y=1.9, Z=2.3))  # foot 15, head 24

    def test_diagonal_and_adjacent_flames_are_not_body_contact(self):
        row = self.sample(13, 16, 14)  # 14 is across the row boundary and must be excluded.
        self.assertEqual((2, 1, 0), (row["pairs"], row["nearby_only"], row["direct"]))

    def test_head_only_can_be_missed_and_two_heights_count_once(self):
        self.assertEqual(1, self.sample(24)["missed"])
        row = self.sample(15, 24)
        self.assertEqual((1, 1, 0, 0), (row["pairs"], row["direct"], row["nearby_only"], row["missed"]))

    def test_no_wrap_from_top_to_bottom_or_negative_coordinates(self):
        self.assertEqual(0, classify([1 << 13, 0], 1, dict(X=0, Y=1, Z=0))["direct"])
        with self.assertRaises(ValueError):
            classify([0], 1, dict(X=-.01, Y=0, Z=0))
