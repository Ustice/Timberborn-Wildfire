import unittest

from ash_bank import AREA, BANK, CHANNEL, check_deposits, check_hints, check_samples, check_shore


class AshBankTests(unittest.TestCase):
    def setUp(self):
        self.frames = []
        for n in range(2, 135):
            bank = 1 << 9
            if n >= 95:
                bank |= 1 << 12
            self.frames.append(f"BANK sample={n} bank={bank} river={512 if n < 94 else 0} removed={int(n >= 94)}")

    def test_stays_fertile_until_the_channel_washes_out(self):
        check_samples("\n".join(self.frames))

    def test_rejects_short_trace_missing_mass_and_delayed_grade(self):
        for broken in [self.frames[1:], self.frames[:-1], self.frames + [self.frames[-1]],
                       self.frames[:92] + self.frames[93:]]:
            with self.assertRaisesRegex(ValueError, "history"):
                check_samples("\n".join(broken))
        for n, old, new in [(94, "bank=512", "bank=4608"), (95, "bank=4608", "bank=512"),
                            (95, "bank=4608", "bank=0"), (97, "bank=4608", "bank=5120"),
                            (94, "river=0", "river=512"), (94, "removed=1", "removed=0"),
                            (97, "removed=1", "removed=2")]:
            log = self.frames.copy()
            log[n - 2] = log[n - 2].replace(old, new)
            with self.subTest(n=n, old=old, new=new), self.assertRaises(ValueError):
                check_samples("\n".join(log))

    def test_returning_badtide_requires_dry_polluted_soil_beside_badwater(self):
        # Channel floor is one level below the bank.
        terrain = ["1"] * (5 * AREA)
        terrain[CHANNEL] = "0"

        def check(dose, river, bank="0", flooded=True):
            water = ["0"] * AREA
            water[BANK % AREA], water[CHANNEL % AREA] = bank, river
            soil = ["0"] * AREA
            soil[BANK % AREA] = dose
            state = {
                "TerrainMap": {"Voxels": {"Array": " ".join(terrain)}},
                "SoilContaminationSimulator": {"ContaminationLevels": {"Array": " ".join(soil)}},
                "WaterMapNew": {"WaterColumns": {"Array": " ".join(water)}},
            }
            check_shore(state, 6 * AREA, flooded)

        badwater = "0.2:0.7:0:4:0"
        check("0", "0", flooded=False)
        check("0.44", badwater)
        for args in [("0", badwater), ("0.44", "0.2:0:0:4:0"), ("0.44", "0:0.7:1:4:0"),
                     ("0.44", badwater, "0.1:0:0:5:0"), ("0.44", "0", "0", False)]:
            with self.subTest(args=args), self.assertRaises(ValueError):
                check(*args)

    def test_smoke_may_add_other_deposits_but_cannot_replace_the_bank_pile(self):
        bank = f"ASH\t{BANK}\t3\t1\t0\t251\t391\t2\t453\t453"
        nearby = bank.replace(str(BANK), str(BANK + 128))
        check_deposits(nearby + "\n" + bank, "fallout", 391)
        for broken in [nearby, bank.replace("251", "387"), bank.replace("\t3\t", "\t1\t"),
                       bank + "\n" + bank, bank + "\n" + bank.replace(str(BANK), str(CHANNEL))]:
            with self.subTest(broken=broken), self.assertRaises(ValueError):
                check_deposits(broken, "fallout", 391)

    def test_dry_piles_keep_their_loose_source_and_day_at_the_current_tick(self):
        rows = [f"ASH\t{cell}\t1\t1\t0\t251\t254\t2\t453\t453" for cell in (BANK, CHANNEL)]
        check_deposits("\n".join(rows), "dry", 254)
        for pile in range(2):
            for column, value in [(4, 7), (6, 253), (8, 452), (9, 452)]:
                columns = rows[pile].split("\t")
                columns[column] = str(value)
                changed = rows.copy()
                changed[pile] = "\t".join(columns)
                with self.subTest(pile=pile, column=column), self.assertRaisesRegex(ValueError, "ledger"):
                    check_deposits("\n".join(changed), "dry", 254)

    def test_held_selection_has_correct_hover_help_before_and_after_smoke(self):
        clean = ("HINT picked=True enabled=True good=Fertile ash "
                 "tip=Contaminated soil can spoil this ash. Floods can wash it away.")
        toxic = ("HINT picked=True enabled=True good=Contaminated ash "
                 "tip=Ash can pick up contamination from soil, fuel or toxic smoke.")
        log = "\n".join(["SEASON dry day=453", clean, "SEASON after day=453", toxic, "SEASON fallout day=453", toxic])
        check_hints(log)
        for broken in [log.replace("True", "False"), log.replace(toxic, clean, 1), log + "\n" + toxic,
                       log.replace("after", "dry"), log.replace("can spoil", "won't spoil"),
                       log.replace("soil, fuel", "fuel"), log.replace(toxic, "", 1)]:
            with self.subTest(broken=broken), self.assertRaises(ValueError):
                check_hints(broken)


if __name__ == "__main__":
    unittest.main()
