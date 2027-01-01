import json
from pathlib import Path
from tempfile import TemporaryDirectory
from unittest import TestCase
from zipfile import ZipFile

from fan import compare, compare_direction, compare_warehouse, passages, plume, warehouse_fire, records, score, windows
from fan_circuit import check_sensor_coverage, check_strokes, check_wire, circuit
from fan_fixture import dispatches, state


class DirectionTest(TestCase):
    def rows(self, high):
        return [dict(plume=i, tick=100+i, emitted=7 if i % 8 == 2 else 0,
                     street=6-high if i % 8 == 3 else 0, above=high if i % 8 == 3 else 0)
                for i in range(32)]

    def test_measure_rise_relative_to_natural_lift_on_the_same_ticks(self):
        results = {"reload-level": plume(self.rows(2)), "reload-updraft": plume(self.rows(4))}
        ticks = list(range(100, 132))
        compare_direction(results, ticks)
        with self.assertRaisesRegex(ValueError, "windows"):
            compare_direction(results, list(range(101, 133)))
        results["reload-updraft"] = plume(self.rows(2))
        with self.assertRaisesRegex(ValueError, "shift smoke"):
            compare_direction(results, ticks)

    def test_no_lost_ticks_changed_dose_or_residual_plume(self):
        for i, field in [(18, "tick"), (10, "emitted"), (2, "above")]:
            with self.subTest(field=field), self.assertRaises(ValueError):
                rows = self.rows(2)
                rows[i][field] += 1
                plume(rows)


class FanTest(TestCase):
    def log(self, power):
        return "\n".join(
            f"FAN sample={i} tick={i + 10} revision={i + 4} power={power} angle={10 if power else 0} "
            f"reach=6 grade=5 source=68,58,17 emitted={5 if i < 30 and i % 5 == 0 else 0} near=2 downstream=1 "
            f"outlet={3 if i == 4 else 0},0 road=0,{3 if i == 5 else 0},0,0"
            for i in range(31))

    def samples(self, power=1000):
        return list(records(self.log(power)))

    def test_warehouse_requires_smoke_reduction_only_at_the_original_full_power_crossing(self):
        burn = [dict(burning=3, fuel=2, water=0, heat=15, gas=5)]
        pair = {"run-fire": dict(near=25), "stop-fire": dict(near=30)}
        compare_warehouse(pair, burn, burn)
        with self.assertRaisesRegex(ValueError, "burn histories"):
            compare_warehouse(pair, burn, [dict(burn[0], gas=4)])
        for near in (30, 31):
            pair["run-fire"]["near"] = near
            with self.assertRaisesRegex(ValueError, "inlet smoke"):
                compare_warehouse(pair, burn, burn)
        compare_warehouse({"run-near": dict(near=28), "stop-near": dict(near=28)}, burn, burn)
        compare_warehouse({"auto-fire": dict(near=46), "fixed-fire": dict(near=46)}, burn, burn)

    def test_fire_needs_actual_burning_fuel_and_no_injected_smoke(self):
        fire = [dict(fire=i, fuel=4, burning=0, hot=0, smoky=0, gas=0, heat=0, water=3) for i in range(31)]
        with self.assertRaisesRegex(ValueError, "did not burn"):
            warehouse_fire(fire)
        fire[1].update(burning=2, smoky=1, heat=15, water=0)
        fire[-1].update(fuel=0)
        with self.assertRaisesRegex(ValueError, "produces smoke"):
            warehouse_fire(fire)
        fire[1].update(gas=5)
        self.assertEqual(warehouse_fire(fire), dict(burning=1, heatSamples=0, smokeSamples=1))
        samples = self.samples()
        for row in samples:
            row.update(source=[68, 58, 16], grade=0)
        with self.assertRaisesRegex(ValueError, "smoke dose"):
            score(samples, True, 0, fire_lane=70)
        for row in samples:
            row.update(emitted=0)
        self.assertEqual(score(samples, True, 0, fire_lane=70)["outlet"], 1)

    def test_short_outlet_reaches_the_discharge_only_in_near_lane(self):
        samples = self.samples()
        for row in samples:
            row.update(reach=3, downstream=0, source=[68, 58, 16], grade=0, emitted=0)
        self.assertEqual(score(samples, True, 0, fire_lane=69)["reach"], 3)
        with self.assertRaisesRegex(ValueError, "reach"):
            score(samples, True, 0, fire_lane=70)
        samples[2]["downstream"] = 8
        with self.assertRaisesRegex(ValueError, "Impossible smoke"):
            score(samples, True, 0, fire_lane=69)

    def test_direction_depends_on_when_smoke_reaches_each_tile(self):
        # Tile zero closes right after an eastbound traveler has left it.
        road = [[0] * 4 for _ in range(5)]
        road[4][0] = 3
        self.assertEqual(windows(road, 1), 1)
        self.assertEqual(windows(road, -1), 0)

    def test_count_actual_passages_separately_from_possible_starts(self):
        rows = []
        for tick in range(32):
            for actor, trip in enumerate([[69, 70, 70, 71, 72, 71, 70, 69], [69, 70, None, 71, 72],
                                          [69, 71, 72], [72, 71, 70]]):
                x = trip[tick] if tick < len(trip) else None
                tile = f"{x},58,16" if x else "-"
                site = "TaintedSmoke" if tick == 1 else "Clear"
                if actor == 1 and tick == 2:
                    tile, site = "70,59,16", "Smoke"
                rows.append(f"{tick}\t{actor}\t{tile}\t{site}")
        ticks = list(range(31))
        self.assertEqual(passages(rows, ticks), dict(east=1, west=1, roadSamples=18, roadExposed=4,
                                                    outletSamples=1, outletExposed=1,
                                                    spans=dict(east=2, west=1)))
        with self.assertRaisesRegex(ValueError, "Traffic missing"):
            passages(rows[4:], ticks)

    def test_checks_each_treatment_and_counts_exposure_beyond_the_crossing(self):
        for power in [0, 1000]:
            self.assertEqual(score(self.samples(power), power > 0, 5),
                             dict(reach=6, near=62, downstream=31, blocked=1, outlet=1, east=26, west=26,
                                  toWheel=25, fromWheel=24))

    def test_sustained_source_requires_all_three_cells_and_a_clearance_window(self):
        rows = self.samples()
        for i, row in enumerate(rows):
            row.update(radius=1, emitted=5 if i < 22 and i % 2 == 0 else 0)
        self.assertEqual(score(rows, True, 5, wide=True)["near"], 62)
        for i, key, value, reason in [(7, "radius", 0, "width"), (20, "emitted", 0, "dose"),
                                      (22, "emitted", 5, "dose")]:
            with self.assertRaisesRegex(ValueError, reason):
                score([s if j != i else {**s, key: value} for j, s in enumerate(rows)], True, 5, wide=True)
        with self.assertRaisesRegex(ValueError, "width"):
            score(rows, True, 5)

    def test_rejects_unmatched_streets_or_false_power(self):
        for key, value, reason in [("emitted", 5, "dose"), ("revision", 30, "Skipped"), ("tick", 55, "Skipped"),
                                   ("grade", 0, "grade"), ("reach", 7, "Outlet"),
                                   ("power", 0, "power"), ("outlet", [-1, 0], "outlet"), ("outlet", [0], "outlet"),
                                   ("source", [70, 58, 17], "upwind"), ("downstream", 29, "smoke reading")]:
            with self.subTest(key=key):
                rows = self.samples()
                rows[3][key] = value
                with self.assertRaisesRegex(ValueError, reason):
                    score(rows, True, 5)
        stopped = self.samples(0)
        stopped[-1]["angle"] = 1
        with self.assertRaisesRegex(ValueError, "Rotor"):
            score(stopped, False, 5)

    def test_shared_shaft_demand_follows_each_sensor_reading(self):
        def sample(i, hp):
            return dict(circuit=i, smoke=3 if i in (4, 20) else 0, signal=int(i in (4, 20)),
                        input=hp, supply=315, demand=500 + hp, credit=0)
        fixed = [sample(i, 50) for i in range(31)]
        auto = [sample(i, 50 if i in (4, 20) else 0) for i in range(31)]
        self.assertEqual(circuit(fixed, False, 0), [573] * 31)
        self.assertEqual(circuit(auto, True, 0), [0] * 4 + [573] + [0] * 15 + [573] + [0] * 10)
        thin = [dict(row, smoke=row["signal"], taint=5 * row["signal"]) for row in auto]
        self.assertEqual(circuit(thin, True, 0, taint=True), circuit(auto, True, 0))
        with self.assertRaisesRegex(ValueError, "output"):
            circuit(thin, True, 0)
        with self.assertRaisesRegex(ValueError, "contamination"):
            circuit(auto, True, 0, taint=True)
        with self.assertRaisesRegex(ValueError, "automatic"):
            circuit(auto[:20] + [sample(20, 0)] + auto[21:], True, 0)
        # Same number of powered samples in both plumes, one step late.
        shifted = [sample(i, 50 if i in (5, 21) else 0) for i in range(31)]
        with self.assertRaisesRegex(ValueError, "sample 4"):
            circuit(shifted, True, 0)
        with self.assertRaisesRegex(ValueError, "Fixed"):
            circuit(auto, False, 0)
        with self.assertRaisesRegex(ValueError, "automatic"):
            circuit(fixed, True, 0)
        with self.assertRaisesRegex(ValueError, "credit"):
            circuit(auto, True, 146)
        for key, value, reason in [("demand", 500, "load"), ("supply", 0, "load"),
                                   ("signal", 0, "output"), ("smoke", 2, "output")]:
            with self.assertRaisesRegex(ValueError, reason):
                circuit(auto[:4] + [{**auto[4], key: value}] + auto[5:], True, 0)

    def test_smoke_switch_still_reports_contamination_through_both_plumes(self):
        for automatic in (False, True):
            rows = []
            for i in range(31):
                smoke = {4: 4, 20: 4, 21: 2}.get(i, 0)
                signal = int(smoke >= 3)
                load = 50 if signal or not automatic else 0
                rows.append(dict(circuit=i, smoke=smoke, taint=5 if smoke else 0, signal=signal,
                                 input=load, supply=315, demand=500 + load, credit=0))
            circuit(rows, automatic, 0)
            for i, grade in ((4, 3), (21, 0), (22, 5), (20, None)):
                changed = rows[i].copy()
                if grade is None:
                    del changed["taint"]
                else:
                    changed["taint"] = grade
                reason = f"contamination.*sample {i}"
                with self.subTest(automatic=automatic, i=i), self.assertRaisesRegex(ValueError, reason):
                    circuit(rows[:i] + [changed] + rows[i+1:], automatic, 0)

    def test_sensor_peak_covers_the_previous_fan_strip(self):
        # Sample 3 in the wide trial has eight bands across the two
        # inlet cells. Both 3 and 4 would turn the motor on at sample 4.
        clear = dict(near=0, downstream=0, reach=5)
        rows = [dict(smoke=3), dict(smoke=4)]
        for strip in (dict(clear, near=8), dict(clear, downstream=10),
                      dict(clear, reach=4, downstream=7), dict(clear, reach=6, downstream=17)):
            check_sensor_coverage([strip, clear], rows)
            with self.subTest(strip=strip), self.assertRaisesRegex(ValueError, "sample 1"):
                check_sensor_coverage([strip, clear], rows[::-1])
        # A sixth cell can carry seven bands outside the sensor box.
        check_sensor_coverage([dict(clear, reach=6, downstream=7), clear], [dict(smoke=0)] * 2)

    def test_saved_sensor_keeps_both_readings_and_switches_on_the_selected_metric(self):
        def block(x, y):
            return dict(Coordinates=dict(X=x, Y=y, Z=16))

        data = dict(Metric="Contamination", Threshold=1, Mode="GreaterOrEqual", Smoke=2, Contamination=5)
        output = dict(State="On")
        parts = {"BlockObject": block(71, 59), "Wildfire.AirQualitySensor": data, "Automator": output}
        entities = {
            "sensor": dict(Id="sensor", Template="Wildfire.AirQualitySensor.IronTeeth", Components=parts),
            "fan": dict(Id="fan", Template="Wildfire.SmokeFan.IronTeeth",
                        Components=dict(BlockObject=block(70, 56), Automatable=dict(Input="sensor"))),
        }
        self.assertEqual(check_wire(entities, True, taint=True, smoke=2, contamination=5), "sensor")
        output["State"] = "Off"
        with self.assertRaisesRegex(ValueError, "signal"):
            check_wire(entities, True, taint=True, smoke=2, contamination=5)
        data.update(Metric="Smoke", Threshold=3)
        check_wire(entities, True, smoke=2, contamination=5)
        with self.assertRaisesRegex(ValueError, "reading"):
            check_wire(entities, True, smoke=2)
        # Dense clean smoke must leave a contamination-only switch off.
        data.update(Metric="Contamination", Threshold=1, Smoke=4, Contamination=0)
        check_wire(entities, True, taint=True, smoke=4)

    def test_shared_wheel_uses_previous_smoke_and_current_power_even_at_restart(self):
        # The switch closes on the step after smoke reaches the intake.
        # The last two samples cover an empty line and a stopped wheel.
        samples = [dict(near=near, downstream=far, power=power) for near, far, power in
                   [(5, 0, 0), (2, 0, 573), (8, 4, 573), (0, 0, 573), (2, 0, 573), (2, 0, 0)]]
        rows = [dict(credit=value) for value in (584, 730, 876, 22, 22, 22)]
        check_strokes(samples, rows, 584)
        for i, wrong in enumerate((0, 584, 730, 876, 168, 168)):
            with self.subTest(i=i), self.assertRaisesRegex(ValueError, "credit"):
                check_strokes(samples, rows[:i] + [dict(credit=wrong)] + rows[i+1:], 584)
        for near, far in [(0, 1), (8, 7)]:
            with self.assertRaisesRegex(ValueError, "open fan stroke"):
                check_strokes([dict(samples[0], near=near, downstream=far)] + samples[1:], rows, 584)

    def test_warehouse_compares_the_same_fire_with_continuous_automatic_and_idle_fans(self):
        def readings(threshold, fixed=False):
            rows = []
            for i in range(31):
                smoke = 4 if 3 <= i < 25 else 2 if i == 25 else 0
                signal = int(smoke >= threshold)
                hp = 50 if fixed or signal else 0
                rows.append(dict(circuit=i, smoke=smoke, taint=0, signal=signal, input=hp,
                                 supply=315, demand=500 + hp, credit=0))
            return rows

        automatic = readings(3)
        self.assertEqual(circuit(automatic, True, 0, fire_threshold=3), [0]*3 + [573]*22 + [0]*6)
        self.assertEqual(circuit(readings(3, True), False, 0, fire_threshold=3), [573]*31)
        self.assertEqual(circuit(readings(7), True, 0, fire_threshold=7), [0]*31)
        with self.assertRaisesRegex(ValueError, "sensor output"):
            circuit(automatic, True, 0, fire_threshold=7)
        with self.assertRaisesRegex(ValueError, "demand did not follow"):
            circuit(readings(3, True), True, 0, fire_threshold=3)
        # A low reading and a cleared reading both switch the fan off.
        with self.assertRaisesRegex(ValueError, "did not clear"):
            circuit(automatic[:-1] + [dict(automatic[-1], smoke=2)], True, 0, fire_threshold=3)
        with self.assertRaisesRegex(ValueError, "missed the sensor"):
            circuit([dict(row, smoke=0) for row in readings(7)], True, 0, fire_threshold=7)

    def test_compare_checks_reload_and_same_package_and_colony(self):
        with TemporaryDirectory() as tmp:
            root = Path(tmp)
            def save(path, stopped=False, wheel_paused=False, operator="worker", *, opening=False):
                entities = [
                    {"Template": "LargePowerWheel.IronTeeth", "Id": "wheel",
                     "Components": {"PausableBuilding": {"Paused": wheel_paused}}},
                    {"Template": "Wildfire.SmokeFan.IronTeeth", "Id": "fan",
                     "Components": {"Wildfire.SmokeFan": {"Fraction": 125}, "PausableBuilding": {"Paused": stopped},
                                    "BlockObject": {"Coordinates": dict(X=70, Y=56, Z=16)}}},
                    {"Template": "BeaverAdult", "Id": "other", "Components": {"Worker": {"Workplace": "wheel"}}},
                    {"Template": "BeaverAdult", "Id": operator, "Components": {"Worker": {"Workplace": "wheel"}}},
                ]
                for x, y in [(69, 58), (70, 58), (71, 58), (72, 58), (70, 59), (70, 60)]:
                    pos = {"X": x, "Y": y, "Z": 16}
                    entities.append({"Template": "Path", "Id": f"{x},{y}", "Components": {"BlockObject": {"Coordinates": pos}}})
                # 34 fire completions in 57 native updates leave a fifth of a step.
                clock = state(0, 6, 0) if opening else state(57, 40, 2_000_000)
                with ZipFile(path, "w") as archive:
                    archive.writestr("world.json", json.dumps({"Entities": entities, "Singletons": clock}))
            save(root / "wheel.timber", opening=True)
            data = (root / "wheel.timber").read_bytes()
            run, stop = root / "run", root / "stop"
            for trial in run, stop:
                (trial / "copy").mkdir(parents=True)
                (trial / "copy" / (trial.name + ".timber")).write_bytes(data)
                save(trial / "after.timber", stopped=trial == stop)
                (trial / "player-dispatch.tsv").write_text(dispatches(6, 34))
                (trial / "wind.tsv").write_text("".join(f"{i}\t1\t0\t0.6\n" for i in range(7, 41)))
                (trial / "fan").write_text(trial.name)
                (trial / "steam-build.json").write_text('{"build":"same"}')
                (trial / "player-package.json").write_text('{"Scripts/Wildfire.Core.dll":"a"}')
                (trial / "game.log").write_text("FAN start credit=125 rotor=(1,2,3)\n" +
                                                self.log(1000 if trial == run else 0))
            self.assertEqual(set(compare(run, stop)), {"run", "stop"})
            # Both runs still agree with each other if the same warmup step is early.
            for trial in run, stop:
                (trial / "player-dispatch.tsv").write_text(dispatches(6, 34).replace("2\t7\n", "1\t7\n", 1))
            with self.assertRaisesRegex(ValueError, "Mistimed"):
                compare(run, stop)
            for trial in run, stop:
                (trial / "player-dispatch.tsv").write_text(dispatches(6, 34))
            after = stop / "after.timber"
            save(after, stopped=True, wheel_paused=True)
            with self.assertRaisesRegex(ValueError, "wheel state"):
                compare(run, stop)
            save(after, stopped=True, operator="replacement")
            with self.assertRaisesRegex(ValueError, "crew changed"):
                compare(run, stop)
            save(after)
            with self.assertRaisesRegex(ValueError, "fan state"):
                compare(run, stop)
            save(after, stopped=True)
            wind = stop / "wind.tsv"
            original_wind = wind.read_text()
            wind.write_text(original_wind.replace("15\t1\t0", "15\t0\t1"))
            with self.assertRaisesRegex(ValueError, "wind during plume"):
                compare(run, stop)
            wind.write_text(original_wind)
            trace = run / "traffic"
            trace.write_text("1")
            with self.assertRaisesRegex(ValueError, "traffic instrumentation"):
                compare(run, stop)
            trace.unlink()
            log = stop / "game.log"
            original = log.read_text()
            log.write_text(original.replace("credit=125", "credit=0"))
            with self.assertRaisesRegex(ValueError, "Fraction"):
                compare(run, stop)
            log.write_text(original.replace("road=0,3,0,0", "road=0,0,0,0"))
            with self.assertRaisesRegex(ValueError, "baseline"):
                compare(run, stop)
            log.write_text(original)
            (stop / "copy" / "stop.timber").write_bytes(data + b"different")
            with self.assertRaisesRegex(ValueError, "settlements"):
                compare(run, stop)
            (stop / "player-package.json").write_text('{"Scripts/Wildfire.Core.dll":"b"}')
            with self.assertRaisesRegex(ValueError, "packages"):
                compare(run, stop)
