from types import SimpleNamespace
from unittest import TestCase

from fire_clock import Clock
from mist import hauling_legs, passages, recall_trip, repeated, shift_response, warning_window, west_bank_job
from mist_refill import (check_pickup, check_refill_steps, check_street, confirm_delivery, heat_window,
                         refill_operator, return_trip)
from traffic import require_paths


class MistTest(TestCase):
    def test_recall_tracks_one_worker_from_warning_to_spray(self):
        log = "\n".join([
            "MIST operator=0 tick=61 actor=-1 job=- warning=False",
            "MIST operator=1 tick=62 actor=4 job=MistTower warning=True",
            "MIST operator=2 tick=63 actor=4 job=WaitInsideIdlyWorkplaceBehavior warning=False",
            "MIST operator=3 tick=64 actor=4 job=WaitInsideIdlyWorkplaceBehavior warning=False",
        ])
        lines = ["62\t4\t-\tAbsent\t-\t-\t-\t-",
                 "63\t4\t25,27,3\tClear\tClear\tClear\tWaitInsideIdlyWorkplaceBehavior\tWalkInsideExecutor"]
        result = dict(active=[1], staffed=[3], sprays=[22])
        ticks = [61, 62, 63, 64]
        self.assertEqual(recall_trip(log, ticks, lines, result), dict(warning=1, walk_samples=1, arrival=3))
        with self.assertRaisesRegex(ValueError, "entered danger"):
            recall_trip(log, ticks, [lines[0], lines[1].replace("Clear", "TaintedSmoke")], result)
        with self.assertRaisesRegex(ValueError, "Lost the recalled"):
            recall_trip(log.replace("tick=63 actor=4", "tick=63 actor=5"), ticks, lines, result)
        with self.assertRaisesRegex(ValueError, "stale route warning"):
            recall_trip(log.replace("warning=False", "warning=True"), ticks, lines, result)

    def test_operator_only_owns_the_fixed_delivery_after_pickup(self):
        tower = dict(Id="tower")
        water = dict(Good="Water", Amount=4)
        booking = dict(Inventory="tower:Wildfire.MistWater", GoodAmount=water, FixedAmount=True, ConsumeGood=False)
        components = dict(Worker=dict(Workplace="tower"), GoodCarrier=dict(CarriedGood=dict(GoodAmount=water)))
        worker = dict(Id="operator", Components=components)

        def check(loaded, **claims):
            components["GoodReserver"] = claims
            return refill_operator({"operator": worker}, tower, loaded=loaded)

        self.assertIs(check(True, CapacityReservation=booking), worker)
        for change in [dict(FixedAmount=False), dict(ConsumeGood=True), dict(Inventory="elsewhere"),
                       dict(GoodAmount=dict(Good="Water", Amount=3))]:
            with self.subTest(change=change), self.assertRaises(ValueError):
                check(True, CapacityReservation=booking | change)
        with self.assertRaisesRegex(ValueError, "stock reservation"):
            check(True, CapacityReservation=booking, StockReservation=dict(Inventory="source"))

        del components["GoodCarrier"]
        self.assertIs(check(False), worker)
        for claim in ("StockReservation", "CapacityReservation"):
            with self.subTest(claim=claim), self.assertRaises(ValueError):
                check(False, **{claim: dict(Inventory="elsewhere")})

    def test_protected_tower_keeps_its_operator_through_the_last_heat_reading(self):
        row = dict(water="3", state="0", staffed="True", heat="5", wet="1", peak="5", reserve="200")
        self.assertEqual(heat_window([row] * 19, True)["spent"], 0)
        with self.assertRaisesRegex(ValueError, "Unstaffed"):
            heat_window([row] * 18 + [dict(row, staffed="False")], True)

    def test_operator_keeps_water_and_capacity_until_one_delivery(self):
        rows = [{"return": str(i), "tick": str(i), "cargo": "4", "held": "4", "water": "0",
                 "safe": "True", "smoke": "0", "staffed": "False"} for i in range(41)]
        for row in rows[9:]:
            row.update(cargo="0", held="0", water="4", staffed="True")
        self.assertEqual(return_trip(rows, False), dict(delivered=9, unsafe=0, peak=0))
        with self.assertRaisesRegex(ValueError, "Missing plume"):
            return_trip(rows, True)
        rows[3].update(smoke="6", safe="False")
        self.assertEqual(return_trip(rows, True), dict(delivered=9, unsafe=1, peak=6))
        for i, change in [(2, dict(held="0")), (5, dict(water="4")), (10, dict(cargo="4"))]:
            with self.subTest(i=i), self.assertRaisesRegex(ValueError, "reservation"):
                return_trip([*rows[:i], rows[i] | change, *rows[i + 1:]], True)

    def test_return_distinguishes_requested_smoke_from_observed_contamination(self):
        rows = [{"return": str(i), "tick": str(i), "cargo": "4" if i < 9 else "0", "held": "4" if i < 9 else "0",
                 "water": "0" if i < 9 else "4", "safe": "True", "staffed": str(i >= 9),
                 "smoke": "6" if i == 3 else "0", "tainted": "4" if i == 3 else "0",
                 "sources": "5" if i < 10 else "0"} for i in range(41)]
        self.assertEqual(return_trip(rows, True)["taintedPeak"], 4)
        for i, change in [(3, dict(tainted=0)), (3, dict(tainted=7)), (8, dict(sources=4)), (10, dict(sources=5))]:
            with self.subTest(i=i, change=change), self.assertRaises(ValueError):
                return_trip([*rows[:i], rows[i] | change, *rows[i + 1:]], True)
        rows[3].pop("tainted")
        with self.assertRaisesRegex(ValueError, "Incomplete"):
            return_trip(rows, True)

    def test_reloaded_cloud_cannot_spend_again_or_wait_for_the_next_shift(self):
        def sample(i):
            pulse = i in (0, 6, 15)
            left = max(0, 2 - (i if i < 17 else i - 17))
            return dict(sample=i, completed=i, revision=i, present=str(i >= 15), bands=3 if pulse else 0,
                        dose=63 if pulse else 0, state=(left << 12) | (0x555 if left else 0),
                        water=3 if i < 17 else 2, foot="0",
                        ash=4 if i < 2 else 10, smoke=str({1: 12, 7: 12, 8: 6, 16: 8}.get(i, 0)))

        rows = [sample(i) for i in range(22)]
        self.assertEqual(shift_response(rows, 3), dict(returned=15, spray=17, smoke=[12, 18, 8]))
        for i, edit, error in [(1, dict(water=2), "debit"), (2, dict(state=1 << 12), "duration"),
                               (17, dict(state=2 << 12), "droplet"), (18, dict(state=(1 << 12) | 2), "droplet"),
                               (6, dict(dose=31), "plume"), (9, dict(present="True"), "staffing"),
                               (2, dict(ash=4), "settle"), (7, dict(smoke="0"), "street smoke")]:
            with self.subTest(edit=edit), self.assertRaisesRegex(ValueError, error):
                shift_response(rows[:i] + [dict(rows[i], **edit)] + rows[i+1:], 3)

    def test_empty_tank_requires_a_new_paid_spray_after_each_heat_pulse(self):
        rows = [dict(water="3", state="0", staffed="True", heat="0", wet="1", peak="0", reserve="40")
                for _ in range(19)]
        for n, pulse in enumerate((1, 7, 13)):
            rows[pulse].update(heat="5", peak="5")
            for i, row in enumerate(rows[pulse + 1:pulse + 7]):
                row.update(water=str(2 - n), state=str((10922, 6826)[i] if i < 2 else 0))
        self.assertEqual(heat_window(rows, False), dict(spent=3, peak=5, hot=3, wet=18, heat=15))
        for i, bad in [(2, "8192"), (3, "4096"), (4, "1")]:
            with self.subTest(i=i), self.assertRaises(ValueError):
                heat_window(rows[:i] + [dict(rows[i], state=bad)] + rows[i+1:], False)
        rows[14]["water"] = "1"
        with self.assertRaisesRegex(ValueError, "debit"):
            heat_window(rows, False)

    def test_a_returning_operator_must_keep_the_load_and_wait_for_the_reserve(self):
        trip = dict(water="0", reserved="4", cargo="4", reserve="200", peak="0", state="0", staffed="True")
        full = dict(trip, water="4", reserved="0", cargo="0")
        rows = [trip, trip.copy(), full, dict(full, peak="5"), full, full, full, full,
                dict(full, reserve="40", peak="5"), dict(full, reserve="40", water="3", state="10922")]
        self.assertEqual(confirm_delivery(rows, resumed=True), 2)
        for i, bad in [(1, dict(cargo="0")), (2, dict(reserved="4")), (4, dict(water="3")),
                       (1, dict(state="10922")), (9, dict(staffed="False")), (9, dict(state="8192"))]:
            with self.subTest(i=i), self.assertRaises(ValueError):
                confirm_delivery(rows[:i] + [dict(rows[i], **bad)] + rows[i+1:], resumed=True)

    def test_empty_tower_keeps_the_reservation_until_pickup(self):
        idle = dict(water="0", state="0", reserve="40", reserved="0", cargo="0", staffed="True")
        held = dict(idle, reserved="4")
        rows = [idle] * 19 + [held, dict(held, staffed="False")]
        check_pickup(rows)
        for bad in [dict(water="4"), dict(reserved="0"), dict(cargo="4"), dict(state="10922")]:
            with self.subTest(bad=bad), self.assertRaises(ValueError):
                check_pickup(rows[:-1] + [rows[-1] | bad])

    def test_refill_must_show_a_booking_by_departure_even_if_pickup_succeeds(self):
        idle = dict(water="0", state="0", reserve="40", reserved="0", cargo="0", staffed="True")
        away = dict(idle, staffed="False")
        with self.assertRaises(ValueError):
            check_pickup([idle] * 20)
        with self.assertRaises(ValueError):
            check_pickup([idle] * 19 + [away, dict(away, reserved="4")])
        check_pickup([idle] * 19 + [dict(away, reserved="4")])

    def test_resumed_load_uses_the_saved_phase_through_delivery_and_spray(self):
        opening = Clock(100, 4_000_000, 700)
        rows = [dict(heat="0", peak="0", wet="0")] * 10
        events = [(update, 101 + i) for i, update in enumerate((1, 3, 5, 6, 8, 10, 11, 13, 15))]
        cells = [0] * (50 * 50 * 5)

        def saved(tick, phase, time):
            return SimpleNamespace(tick=tick, phase=phase, time=time, cells=cells)

        restored = saved(*opening)
        full = saved(102, 2_000_000, 703)
        spray = saved(109, 4_000_000, 715)

        def check(trace, delivery=full):
            check_refill_steps(rows, opening, [(0, restored), (2, delivery), (9, spray)], trace)

        check(events)
        with self.assertRaisesRegex(ValueError, "Mistimed"):
            check([(2, 101), *events[1:]])
        with self.assertRaisesRegex(ValueError, "clock drifted"):
            check(events, saved(102, 0, 703))
        with self.assertRaisesRegex(ValueError, "fire tick"):
            check(events, saved(103, 4_000_000, 705))

    def test_paused_reload_cannot_advance_one_native_update_without_a_fire_step(self):
        opening = Clock(100, 2_000_000, 700)
        restored = SimpleNamespace(tick=100, phase=8_000_000, time=701, cells=[0] * (50 * 50 * 5))
        rows = [dict(heat="0", peak="0", wet="0")]
        with self.assertRaisesRegex(ValueError, "paused"):
            check_refill_steps(rows, opening, [(0, restored)], [])

    def test_refill_heat_and_wetness_include_both_ends_and_heights(self):
        cells = [0] * (50 * 50 * 5)
        cells[28 + 50 * (27 + 50 * 3)] = (2 << 4) | (3 << 10)
        cells[23 + 50 * (27 + 50 * 4)] = (5 << 4) | (1 << 10)
        row = dict(heat="7", peak="5", wet="4")
        check_street(row, cells)
        for key in row:
            with self.subTest(key=key), self.assertRaises(ValueError):
                check_street(row | {key: "0"}, cells)

    def test_hauling_requires_both_ends_and_a_carrier_on_the_street(self):
        west, east = "22,27,3", "29,26,3"
        def arrivals(trip, behavior="CarryRootBehavior"):
            lines = [f"{t}\t0\t{tile}\tClear\t-\t-\t{behavior}\t-" for t, tile in enumerate(trip)]
            return hauling_legs(lines, range(len(lines)))

        trip = [west, "24,27,3", "28,26,3", east, "25,27,3", west]
        self.assertEqual(arrivals(trip), dict(dam=1, pile=1))
        self.assertEqual(arrivals(trip, "Wander"), dict(dam=0, pile=0))
        for gap in ([], ["25,27,3", "-"], ["24,27,4"], ["28,26,3"]):
            self.assertEqual(arrivals([west, *gap, east]), dict(dam=0, pile=0))

    def test_warning_stays_visible_between_pulses_and_clears_afterwards(self):
        start = "MIST ashWarning=True sample=10"
        stop = "MIST ashWarning=False sample=20"
        finish = "MIST panel warned=True visible=False"
        self.assertEqual(warning_window("\n".join([start, stop, finish])), (10, 20))
        for transitions in ([stop], [start], [stop, start], [start, stop, start, stop]):
            with self.assertRaises(ValueError):
                warning_window("\n".join([*transitions, finish]))

    def test_pickup_has_to_supply_the_test_site(self):
        def building(template, x, y, **components):
            components["BlockObject"] = dict(Coordinates=dict(X=x, Y=y, Z=3))
            return dict(Id=template, Template=template + ".Folktails", Components=components)

        site = building("Dam", 21, 28, ConstructionSite={})
        stock = dict(Storage=dict(Goods=[dict(Good="Log", Amount=18)]))
        pile = building("LargePile", 29, 27, **{"Inventory:Stockpile": stock})
        logs = dict(Good="Log", Amount=2)
        order = dict(Inventory="Lodge:ConstructionSite", GoodAmount=logs)
        worker = dict(Template="BeaverAdult", Components=dict(
            GoodCarrier=dict(CarriedGood=dict(GoodAmount=logs)),
            GoodReserver=dict(CapacityReservation=order)))
        entities = dict(pile=pile, site=site, worker=worker)
        with self.assertRaisesRegex(ValueError, "west bank"):
            west_bank_job(entities)
        order["Inventory"] = "Dam:ConstructionSite"
        self.assertEqual(west_bank_job(entities), 2)
        order["GoodAmount"] = dict(Good="Log", Amount=1)
        with self.assertRaisesRegex(ValueError, "west bank"):
            west_bank_job(entities)

    def plume(self, budget=1):
        lines = ["MIST line=(28, 27, 3) along=(-1, 0, 0)"]
        for i in range(25):
            # The easternmost tile is hazardous just after the first pulse.
            road = "3,0,0,0,0,0" if i == 1 else "0,0,0,0,0,0"
            bands = [3, 3, 3, 2, 2, 2][i // 2] if i < 12 and i % 2 == 0 else 0
            dose = 17 if bands else 0
            state = {2: (2 << 12) | 1, 3: (1 << 12) | 1}.get(i, 0) if budget else 0
            lines.append(f"MIST sample={i} revision={i+5} completed={i} present=True state={state} water={3 - (i >= 2)*budget} "
                         f"dose={dose} bands={bands} smoke={int(i == 1)} ash={3 + (i >= 2)} road={road}")
        return "\n".join(lines + [f"MIST repeated budget={budget} massSteps=1 ash=4 remaining={3-budget}"])

    def test_allow_natural_fallout_and_count_both_directions(self):
        for budget in (0, 1):
            self.assertEqual(repeated(self.plume(budget), budget, 24),
                             dict(mask=17, water=budget, initial=3, peak=4, final=4, smoke=1,
                                  blocked=1, west=18, east=19))

    def test_automatic_tower_can_miss_both_plumes_while_restaffing(self):
        lines = ["MIST line=(28, 27, 3) along=(-1, 0, 0)"]
        for i in range(33):
            on = i in (2, 3, 14, 15)
            dose = i in (0, 2, 4, 12, 14, 16)
            lines.append(f"MIST circuit={i} taint={5 if on else 0} signal={'On' if on else 'Off'}")
            lines.append(f"MIST sample={i} revision={i+4} completed={i+4} present=False state=0 water=3 "
                         f"dose={17 if dose else 0} bands={3 if dose else 0} smoke={int(on)} ash=2 road=0,0,0,0,0,0")
        log = "\n".join(lines + ["MIST repeated budget=3 massSteps=4 ash=2 remaining=3"])
        result = repeated(log, 3, 36, circuit="automatic")
        self.assertEqual((result["sprays"], result["staffed"], result["active"]), ([], [], [2, 3, 14, 15]))
        with self.assertRaisesRegex(ValueError, "Operator"):
            repeated(log, 3, 36, circuit="manual")
        with self.assertRaisesRegex(ValueError, "signal"):
            repeated(log.replace("taint=5", "taint=0"), 3, 36, circuit="automatic")
        with self.assertRaisesRegex(ValueError, "Incomplete circuit"):
            repeated(log.replace("circuit=21 ", "circuit=20 "), 3, 36, circuit="automatic")
        with self.assertRaisesRegex(ValueError, "Unstaffed spray"):
            repeated(log.replace("completed=6 present=False state=0", "completed=6 present=False state=8192"),
                     3, 36, circuit="automatic")

    def test_fail_on_unmatched_input_or_missing_treatment(self):
        for before, after, message in [("revision=8 ", "revision=9 ", "Skipped"),
                                       ("dose=17 ", "dose=7 ", "dose"),
                                       ("bands=2 ", "bands=3 ", "bands"),
                                       ("completed=8 ", "completed=9 ", "fire steps"),
                                       ("present=True", "present=False", "Operator"),
                                       ("state=4097", "state=0", "duration"),
                                       ("state=4097", "state=4098", "droplet"),
                                       ("state=8193", "state=8192", "droplet"),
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
