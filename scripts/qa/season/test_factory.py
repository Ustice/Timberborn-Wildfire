import unittest

from check import audit_fields
from factory import contact_steps, firework_blasts, uninterrupted_peak, verify_fireworks


class ContactTests(unittest.TestCase):
    steps = [
        "CONTACT tick=3 cell=17 packed=8193",
        "wildfire_flame_contact tick=3 id=a wet=False",
        "wildfire_flame_contact tick=3 id=b wet=True",
        "CONTACT tick=4 cell=11 packed=37457",
        "wildfire_flame_contact tick=4 id=b wet=True",
        "wildfire_flame_contact tick=4 id=a wet=False",
        "wildfire_flame_injury tick=4 id=a points=-0.25",
        "CONTACT tick=5 cell=11 packed=45649",
        "wildfire_flame_contact tick=5 id=b wet=True",
        "wildfire_flame_injury tick=5 id=b points=-0.25",
    ]

    def test_restore_continues_at_four_and_resident_order_can_change(self):
        for resume in (False, True):
            rows = self.steps[3:] if resume else self.steps
            probes = contact_steps("\nother event\n".join(rows), "a", "b", resume)
            self.assertEqual(probes[4], (11, 37457))
            self.assertEqual(3 in probes, not resume)

    def test_reject_extra_records_and_out_of_order_delivery(self):
        rows = self.steps
        for bad in (rows + [rows[1] + " insulated=True"], rows + [rows[-1] + " extra"],
                    rows[:1] + rows[2:] + [rows[1]], rows[:5] + [rows[6], rows[5]] + rows[7:],
                    rows[3:], rows[:-1]):
            with self.subTest(bad=bad), self.assertRaises(ValueError):
                contact_steps("\n".join(bad), "a", "b", False)

    def test_probe_requires_a_packed_fueled_flame(self):
        for word in (1, 8192, 65537):
            with self.assertRaises(ValueError):
                contact_steps("\n".join(self.steps).replace("8193", str(word)), "a", "b", False)


class DistrictWeatherTests(unittest.TestCase):
    def test_prepared_pond_needs_an_open_bank_and_evidence_of_full_storage_at_departure(self):
        from warehouse_bell import require_bank, verify_full_tank

        wet = "BELL_BANK depth=0.899 banks=2"
        self.assertEqual(require_bank(wet, "paper-bank"), (.899, 2))
        for wrong in (wet.replace("banks=2", "banks=0"), wet.replace("0.899", "0")):
            with self.assertRaises(ValueError):
                require_bank(wrong, "paper-bank")
        trace = "BELL_ROOM tick=0 stock=1199 free=False\nBELL_ROOM tick=7 stock=1200 free=False"
        rows = [("7", "worker", "FetchingWater")]
        verify_full_tank(trace, rows)
        with self.assertRaises(ValueError):
            verify_full_tank(trace.replace("free=False", "free=True", 1), rows)
        with self.assertRaises(ValueError):
            verify_full_tank(trace.replace("tick=7", "tick=6"), rows)

    def test_bank_visits_belong_to_individual_buckets(self):
        from warehouse_bell import check_shore

        visit = "INTAKE tick=12 actor=first phase=AwaitingCredit source=pond at=94.50,68.50,5.00"
        pickup = ("first", "-")
        check_shore(visit, [pickup, ("second", "tank")], "paper-pond")
        check_shore(visit.replace("68.50", "68.44"), [pickup], "paper-bank")
        for point in ("94.50,68.30,5.00", "95.50,68.50,5.00", "96.50,68.50,6.00"):
            with self.assertRaises(ValueError):
                check_shore(visit.split("at=")[0] + "at=" + point, [pickup], "paper-bank")
        for wrong in [[pickup, pickup], [("second", "-")]]:
            with self.assertRaises(ValueError):
                check_shore(visit, wrong, "paper-pond")
        with self.assertRaises(ValueError):
            check_shore(visit, [pickup], "paper-dry")

    def test_extinguishing_the_origin_can_leave_a_flame_inside_the_warehouse(self):
        from district_weather import warehouse_spread

        origin = 92 + 128 * 73
        neighbor = origin - 128
        tiles = {1: {origin}, 2: {origin, neighbor}, 3: {neighbor}, 4: {neighbor, neighbor + 1}, 5: {origin}}
        self.assertEqual(warehouse_spread(tiles), (2, 4, [(1, True), (3, False), (5, True)]))
        self.assertEqual(warehouse_spread({1: {origin}, 2: set()}), (None, None, [(1, True), (2, False)]))

    def test_only_complete_normalized_traces_can_explain_a_wind_change(self):
        from district_weather import read_wind

        still = "1\t0\t0\t0\n"
        east = "2\t1\t0\t0.5\n"
        self.assertEqual(read_wind(still + east, [1, 2], False)[2], (1, 0, 0.5))
        with self.assertRaisesRegex(ValueError, "held"):
            read_wind(still + east, [1, 2], True)
        for bad in [still, east + still, still + still, still + east.replace("0.5", "nan"),
                    still + east.replace("1", "2")]:
            with self.assertRaises(ValueError):
                read_wind(bad, [1, 2], False)

    def test_vertical_flames_share_a_tile_and_smoke_can_diverge_before_fire(self):
        from district_weather import burning_tiles, first_differences

        left = {1: {}, 2: {0: (0x2011, 8)}, 3: {}}
        right = {1: {0: (1, 8)}, 2: {0: (0x2011, 8), 16384: (0x2001, 8)}, 3: {}}
        self.assertEqual(burning_tiles(right[2]), {0})
        self.assertEqual(first_differences(left, right), {"active rows": 1, "smoke": 1, "flame": 2})
        self.assertEqual(first_differences(left, left), {})


class DistrictWarnings(unittest.TestCase):
    def test_wooden_floors_share_an_alarm_but_a_distant_building_can_interrupt(self):
        from factory_day import building_warnings

        def alert(tick, cell):
            return (f"wildfire_timberborn_player_fire_alert_updated tick={tick} focus_cell_index={cell} "
                    'classes=ashaftermath,structureonfire notification_sent=true '
                    'message="Building on fire. Beyond response range."\n')

        first = alert(1, 20)
        disconnected = first.replace("Beyond response range.", "Fire response needs a path to the district.")
        self.assertEqual(1, building_warnings(disconnected, 20, "paper-isolated"))
        awaiting = first.replace("Building on fire. Beyond response range.", "Building caught fire before the keeper reached the Fire Bell.")
        self.assertEqual(1, building_warnings(awaiting, 20, "paper-staff"))
        vacant = awaiting.replace("before the keeper reached", "with no keeper assigned to")
        with self.assertRaisesRegex(ValueError, "Opening"):
            building_warnings(vacant, 20, "paper-staff")
        with self.assertRaisesRegex(ValueError, "Opening"):
            building_warnings(awaiting, 20, "paper-isolated")
        self.assertEqual(3, building_warnings(first + alert(15, 33) + alert(31, 20), 20))
        with self.assertRaisesRegex(ValueError, "Repeated"):
            building_warnings(first + alert(30, 20 + 128*128), 20)
        with self.assertRaisesRegex(ValueError, "Opening"):
            building_warnings(first, 31)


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


class FieldReplayTests(unittest.TestCase):
    def test_air_changes_and_cold_material_marker_are_private(self):
        log = """wildfire_field_updates_verified tick=3
wildfire_timberborn_gpu_dispatch_kernel_completed kernel=ApplyChangedFields tick=4
wildfire_timberborn_gpu_dispatch_kernel_completed kernel=SimulateChangedFields tick=4
wildfire_field_updates tick=4 records=22 fire=1 patched=True
wildfire_field_updates_verified tick=4
wildfire_timberborn_runtime_dispatched tick=4 delta_count=1
wildfire_timberborn_gpu_dispatch_kernel_completed kernel=ApplyChangedFields tick=5
wildfire_field_updates tick=5 records=1 fire=0 patched=False
wildfire_field_updates_verified tick=5
wildfire_timberborn_runtime_dispatched tick=5 delta_count=0
wildfire_field_rest tick=6
wildfire_field_updates_verified tick=6
wildfire_timberborn_runtime_dispatched tick=6 delta_count=0"""
        self.assertEqual(audit_fields(log, 3, 6), 1)
        published = log + "".join(f"\nwildfire_field_published tick={t} full_reads=0 queued=1" for t in range(4, 7))
        self.assertEqual(audit_fields(published, 3, 6), 1)
        for invalid in (published.replace("tick=4 full_reads=0", "tick=4 full_reads=1"),
                        published.replace("tick=5 full_reads=0", "tick=4 full_reads=0"),
                        log.replace("verified tick=3", "verified tick=4"),
                        log.replace("records=22", "records=0"),
                        log.replace("patched=True", "patched=False"),
                        log.replace("delta_count=1", "delta_count=22"),
                        log.replace("tick=6 delta_count=0", "tick=6 delta_count=1")):
            with self.assertRaises(ValueError):
                audit_fields(invalid, 3, 6)


class ContinuousFactoryTests(unittest.TestCase):
    def test_requires_an_unbroken_run_and_two_local_samples(self):
        from pathlib import Path
        from tempfile import TemporaryDirectory

        log = "FACTORY district tick=6 flames=9 peak=6\nFACTORY district tick=12 flames=2 peak=5\n"
        steps = "".join(f"wildfire_timberborn_runtime_dispatched tick={t}\n" for t in range(1, 49))
        with TemporaryDirectory() as directory:
            folder = Path(directory)
            (folder / "factory-48.timber").touch()
            self.assertEqual(uninterrupted_peak(folder, steps + log), 6)
            for invalid in (log, steps + log.replace("tick=12", "tick=6"),
                            steps + log.replace("flames=9", "flames=0")):
                with self.assertRaises(ValueError):
                    uninterrupted_peak(folder, invalid)
            quiet = folder / "dispatch.tsv"
            quiet.write_text("tick\tupdate\telapsed_ms\n" +
                             "".join(f"{t}\t{2*t}\t30.1\n" for t in range(1, 49)))
            self.assertEqual(uninterrupted_peak(folder, log), 6)
            (folder / "factory-3.timber").touch()
            with self.assertRaises(ValueError):
                uninterrupted_peak(folder, log)
