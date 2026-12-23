import base64
import struct
import unittest
from unittest.mock import patch
from uuid import UUID

from smoke_dose import Checkpoint, check_saved_dose, checkpoint, doses, readings


def sample(tick):
    return dict(tick=str(tick), available="true", sampled_beavers="20", exposed_beavers="3",
                skipped_no_position_api="0", skipped_bounded_sampling="0", tainted_aftermath_cells="1")


def dispatch(tick):
    return dict(status="dispatched", tick=str(tick), tracked_beavers="2", decisions_evaluated="2",
                smoke_decisions_applied="1", toxic_smoke_decisions_applied="1", decisions_skipped_cooldown="0",
                decisions_skipped_batch="0", failed_decisions="0", unsupported_decisions="0",
                fire_heat_decisions_applied="0", smoke_exposure_accumulated_samples="3",
                smoke_exposed_samples="2", smoke_recovery_decays="0")


class SmokeDoseTests(unittest.TestCase):
    def test_packaged_steps_are_complete_and_never_fill_gaps_in_diagnostic_logs(self):
        def event(name, fields):
            return name + " " + " ".join(f"{key}={value}" for key, value in fields.items())

        fields = sample(608) | dispatch(608)
        del fields["status"]
        step = event("SMOKE_STEP", dict(fields, dispatcher_enabled="true", living_only="true"))
        prefix = "wildfire_timberborn_beaver_field_"
        diagnostic = (event(prefix + "exposure_sampled", sample(608)) + "\n" +
                      event(prefix + "behavior_dispatched", dispatch(608)))
        for log, player in ((step, True), (diagnostic, False)):
            self.assertEqual(list(doses(*readings(log, 607, 608, player), 8)), [(608, 11)])
            for broken in ("", log + "\n" + log, step + "\n" + diagnostic,
                           step.replace("dispatcher_enabled=true", "dispatcher_enabled=false"),
                           step.replace("living_only=true", "living_only=false"),
                           diagnostic.replace("status=dispatched", "status=failed")):
                with self.subTest(player=player, broken=broken), self.assertRaises(ValueError):
                    readings(broken, 607, 608, player)

    def test_reload_starts_with_saved_dose_then_counts_only_new_decisions(self):
        rows = [dispatch(608), dict(dispatch(609), decisions_evaluated="4", decisions_skipped_cooldown="1",
                                    unsupported_decisions="1", smoke_exposed_samples="3", smoke_recovery_decays="1")]
        self.assertEqual(list(doses([sample(608), sample(609)], rows, 8)), [(608, 11), (609, 10)])

    def test_counters_cannot_hide_partial_sampling_or_lost_decisions(self):
        for field in ("available", "sampled_beavers", "skipped_bounded_sampling", "skipped_no_position_api",
                      "tainted_aftermath_cells", "decisions_skipped_batch", "decisions_skipped_cooldown",
                      "smoke_exposure_accumulated_samples", "smoke_exposed_samples", "smoke_recovery_decays",
                      "decisions_evaluated", "failed_decisions", "fire_heat_decisions_applied"):
            reading, result = sample(608), dispatch(608)
            record = reading if field in reading else result
            record[field] = "1" if record[field] == "0" else "0"
            if field == "smoke_recovery_decays":
                record[field] = "4"
            with self.subTest(field=field), self.assertRaises(ValueError):
                list(doses([reading], [result], 0))

    def test_an_intermediate_counter_reset_cannot_disappear_by_dawn(self):
        reset = dict(dispatch(609), smoke_recovery_decays="0")
        first = dict(dispatch(608), smoke_recovery_decays="1")
        with self.assertRaisesRegex(ValueError, "regressed"):
            list(doses([sample(608), sample(609)], [first, reset], 8))

    def test_child_history_includes_active_and_released_doses_but_never_two_records_for_one_id(self):
        actor = str(UUID(int=1))
        key = base64.b64encode(actor.encode()).decode()
        header = base64.b64encode(struct.pack("<7I", 4, 1, 128, 128, 33, 607, 1)).decode()
        active = f"BEAVER\t{key}\t2\t4\t606\t8\t1\t0\t1"
        released = f"BEAVER\t{key}\t2\t4\t606\t7\t0\t0\t1"

        def read(*records):
            runtime = dict(Snapshot="\n".join(["WF\t2", "OWNED\t" + header, *records]), FirePhaseTicks=0)
            child = dict(Id=actor, Template="BeaverChild", Components=dict(Character=dict(Alive=True)))
            save = dict(Singletons=dict(WildfireRuntime=runtime), Entities=[child])
            with patch("smoke_dose.world", return_value=save):
                return checkpoint("save", 607)

        self.assertEqual(read(active).dose, 8)
        self.assertEqual(read(active).adults, {})
        self.assertEqual(read(released).dose, 7)
        with self.assertRaisesRegex(ValueError, "Duplicate"):
            read(active, released)
        with self.assertRaisesRegex(ValueError, "severity"):
            read(active.replace("\t8\t", "\t7\t"))

    def test_checkpoints_count_children_and_use_the_native_population_only_on_matching_updates(self):
        adult = (2, 4, 606, 8, 1, 0)
        initial = Checkpoint({"a": adult}, {"a": adult}, [], 0)
        saved = Checkpoint({"a": (2, 4, 608, 10, 1, 0), "b": (1, 1, 608, 1, 1, 0)}, {}, [{}] * 19, 8_000_000)

        def verify():
            check_saved_dose(initial, saved, sample(608), dispatch(608), 11)

        verify()
        saved.phase = 4_000_000
        with self.assertRaisesRegex(ValueError, "population"):
            verify()
        saved.residents.append({})
        verify()
        saved.records["b"] = (1, 1, 608, 0, 0, 0)
        with self.assertRaisesRegex(ValueError, "history"):
            verify()

        saved.records["b"] = (1, 1, 608, 1, 1, 0)
        saved.records["c"] = saved.records.pop("a")
        with self.assertRaisesRegex(ValueError, "history"):
            verify()
