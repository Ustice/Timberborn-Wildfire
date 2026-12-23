import base64
import json
import struct
import unittest

from grove import SEED, SITES, check_tainted_smoke, taint_oaks


class GroveSmokeTests(unittest.TestCase):
    def test_dry_soil_cannot_clear_taint_from_the_fuel_fixture(self):
        cells = 128 * 128 * 33
        data = bytearray(112 + 10 * cells)
        struct.pack_into("<7I", data, 0, 4, 1, 128, 128, 33, 522, SEED)
        struct.pack_into("<I", data, 108 + 6 * cells, cells)
        offsets = [112 + 6 * cells + 4 * (i + level * 16384) for i in SITES for level in range(3)]
        for offset in offsets:
            struct.pack_into("<I", data, offset, 0x500c04)

        def changed(mode):
            raw = base64.b64encode(data).decode()
            runtime = {"Snapshot": f"WF\t2\nOWNED\t{raw}"}
            source = json.dumps({"Singletons": {"WildfireRuntime": runtime}}).encode()
            world = json.loads(taint_oaks(source, mode))
            encoded = world["Singletons"]["WildfireRuntime"]["Snapshot"].splitlines()[1].split("\t")[1]
            return base64.b64decode(encoded, validate=True)

        for mode, word in (("5", 0xe500c04), ("fuel", 0x900c04)):
            expected = data.copy()
            for offset in offsets:
                struct.pack_into("<I", expected, offset, word)
            self.assertTrue(changed(mode) == expected)
        with self.assertRaises(ValueError):
            changed("unknown")
        data[offsets[3]] = 0
        with self.assertRaisesRegex(ValueError, "clean oak"):
            changed("fuel")

    def test_ignition_needs_actual_contaminated_smoke_at_each_oak(self):
        air = {i: (3 << 3) | (7 << 6) for i in SITES}
        log = "GROVE_REVIEW tainted=True"
        check_tainted_smoke(air, log, review=True)
        check_tainted_smoke(air, "", review=False)
        for bad in ("", "GROVE_REVIEW tainted=False", log + "\n" + log):
            with self.assertRaisesRegex(ValueError, "warning"):
                check_tainted_smoke(air, bad, review=True)
        for invalid in (0, 7 << 3, 7 << 6, (7 << 3) | (7 << 12)):
            air[SITES[-1]] = invalid
            with self.subTest(transport=invalid), self.assertRaisesRegex(ValueError, "contaminated smoke"):
                check_tainted_smoke(air, log, review=True)
