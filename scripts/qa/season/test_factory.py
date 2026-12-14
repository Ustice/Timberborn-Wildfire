import unittest

from factory import firework_blasts, verify_fireworks


class FireworkTests(unittest.TestCase):
    def test_held_factory_cadence_uses_elapsed_native_time_and_saved_phase(self):
        from types import SimpleNamespace
        from factory import clock_sample

        start = 452 * 768 + 351
        r = SimpleNamespace(time=start + 4, tick=2, phase=4_000_000)
        self.assertEqual(clock_sample(r, 5), 4)
        with self.assertRaises(ValueError):
            clock_sample(r, 6)
        r.phase = 0
        self.assertEqual(clock_sample(r, 6), 4)
        r.phase = 12_000_000
        r.time += 2
        with self.assertRaises(ValueError):
            clock_sample(r, 6)

    def test_rejects_unmatched_early_or_wrong_goods(self):
        trace = ("wildfire_stored_blast tick=61 cell=151070 good=Fireworks amount=1\n"
                 "wildfire_timberborn_changes_registered source=stored_explosives count=7")
        self.assertEqual(firework_blasts(trace), [(61, 1)])
        for bad in [trace.splitlines()[0], trace.replace("61 ", "60 "), trace.replace("Fireworks", "Explosives")]:
            with self.assertRaises(ValueError):
                firework_blasts(bad)

    def test_cargo_counts_once_and_only_completed_blasts_consume_stock(self):
        def stored(name, amount):
            item = {"Good": "Fireworks", "Amount": amount}
            return {"Template": name, "Components": {"Inventory": {"Storage": {"Goods": [item]}}}}

        cargo = {"GoodAmount": {"Good": "Fireworks", "Amount": 5}}
        beaver = {"Template": "BeaverAdult", "Components": {
            "GoodCarrier": {"CarriedGood": cargo}, "GoodReserver": {"CapacityReservation": cargo}}}
        world = {"Entities": [stored("LargeWarehouse.Folktails", 1200), stored("RecoveredGoodStack", 40), beaver]}
        verify_fireworks(world, 72, [(61, 5), (73, 3)])
        with self.assertRaisesRegex(ValueError, "Missing or duplicated"):
            verify_fireworks(world, 96, [(61, 5), (73, 3)])
