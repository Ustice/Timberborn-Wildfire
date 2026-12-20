from unittest import TestCase

from scar import cameras, compare_packages, set_lighting


class SurfaceTest(TestCase):
    def test_lighting_only_changes_the_factory_clock(self):
        raw = b'{"DayNightCycle":{"DayNumber":453,"DayProgress":0.0},"value":0.0000123456789}'
        for mode, time in (("scar-day", b"0.5"), ("scar-night", b"0.875")):
            result = set_lighting(raw, mode)
            self.assertEqual(result, raw.replace(b"0.0}", time + b"}"))
            for unexpected in (result, raw.replace(b"453", b"452"), raw + raw):
                with self.assertRaisesRegex(ValueError, "dawn"):
                    set_lighting(unexpected, mode)

    def test_turning_is_not_zooming(self):
        wide = "SURFACE grove target=70,5,80 zoom=0.4 yaw=12 pitch=52 top=32"
        near = "SURFACE close target=70.5,5.45,81 zoom=-6 yaw=36 pitch=34 top=32"
        log = wide + "\n" + near
        self.assertEqual(cameras(log, "pine"), [wide, near])
        with self.assertRaisesRegex(ValueError, "close zoom"):
            cameras(log.replace("zoom=-6", "zoom=0.4"), "pine")
        with self.assertRaisesRegex(ValueError, "Missing"):
            cameras(wide, "pine")

    def test_cutaway_has_to_hide_the_street(self):
        log = "\n".join(f"SURFACE {name} target=91,5,66 zoom={zoom} yaw=19 pitch=58 top=9"
                        for name, zoom in zip(("street", "below", "near", "timber", "bark"),
                                              (.4, .4, .4, -4.75, -6)))
        with self.assertRaisesRegex(ValueError, "cutaway"):
            cameras(log, "scar")

    def test_allow_only_a_visual_bundle_change(self):
        effects = "ComputeShaders/wildfire_effects_mac"
        baseline = {effects: "a", effects+".manifest": "a", "ComputeShaders/wildfire_visual_mac": "a",
                    "Scripts/Wildfire.Core.dll": "a", "ComputeShaders/wildfire_compute_mac": "a"}
        changed = {**baseline, effects: "b"}
        compare_packages(baseline, changed)
        for key in ("Scripts/Wildfire.Core.dll", "ComputeShaders/wildfire_compute_mac"):
            with self.assertRaisesRegex(ValueError, "Nonvisual"):
                compare_packages(baseline, {**changed, key: "b"})
        with self.assertRaisesRegex(ValueError, "different visual"):
            compare_packages(baseline, {**baseline, effects+".manifest": "b"})
