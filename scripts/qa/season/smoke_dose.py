"""Reconcile the day 216 smoke counters with every saved resident, including children."""
import base64
from dataclasses import dataclass
from uuid import UUID

from check import owned_field, require, tick_samples
from proximity import positions
from windshift import world


@dataclass
class Checkpoint:
    records: dict
    adults: dict
    residents: list
    phase: int

    @property
    def dose(self):
        return sum(entry[3] for entry in self.records.values())


def checkpoint(file, tick):
    save = world(file)
    runtime = save["Singletons"]["WildfireRuntime"]
    lines = runtime["Snapshot"].splitlines()
    _, actual, _ = owned_field(lines, 128)
    require(actual == tick and 0 <= runtime["FirePhaseTicks"] < 10_000_000, f"Expected smoke checkpoint at {tick}")
    adults = {UUID(e["Id"]) for e in save["Entities"] if e["Template"] == "BeaverAdult"}
    residents = [e["Components"]["Character"] for e in save["Entities"]
                 if e["Template"] in ("BeaverAdult", "BeaverChild")]
    records = {}
    for line in lines:
        if not line.startswith("BEAVER\t"):
            continue
        _, encoded, *fields = line.split("\t")
        key = UUID(base64.b64decode(encoded, validate=True).decode())
        require(key not in records, f"Duplicate smoke record at {tick}")
        variant, action, last, dose, exposed, heat, version = map(int, fields)
        require(version == 1 and heat == 0 and variant in (1, 2) and action in (1, 3, 4)
                and 0 <= last <= tick and dose >= 0 and exposed in (0, 1), f"Invalid smoke record at {tick}")
        if exposed:
            # Saved actions are NoOp (1), cough (3) and choke (4). A
            # released record keeps its last action as the dose decays.
            expected = 4 if dose >= 8 else 3 if dose >= 3 else 1
            require(dose > 0 and action == expected, f"Smoke severity differs from active dose at {tick}")
        records[key] = (variant, action, last, dose, exposed, heat)
    return Checkpoint(records, {k: v for k, v in records.items() if k in adults}, residents, runtime["FirePhaseTicks"])


COUNTERS = ("decisions_evaluated", "smoke_decisions_applied", "toxic_smoke_decisions_applied",
            "decisions_skipped_cooldown", "decisions_skipped_batch", "unsupported_decisions",
            "failed_decisions", "fire_heat_decisions_applied", "smoke_exposure_accumulated_samples",
            "smoke_exposed_samples", "smoke_recovery_decays")


def doses(samples, dispatches, opening):
    # The saved dose survives reload. The diagnostic counters start again at zero.
    previous = dict.fromkeys(COUNTERS, 0)
    balance = opening
    for sample, row in zip(samples, dispatches, strict=True):
        tick = int(row["tick"])
        require(sample["tick"] == row["tick"] and sample["available"] == "true"
                and sample["skipped_bounded_sampling"] == sample["skipped_no_position_api"] == "0",
                f"Missed resident observation at {tick}")
        current = {k: int(row[k]) for k in COUNTERS}
        delta = {k: n - previous[k] for k, n in current.items()}
        require(min(delta.values()) >= 0, f"Resident counter regressed at {tick}")
        previous = current
        ordinary, toxic = delta["smoke_decisions_applied"], delta["toxic_smoke_decisions_applied"]
        observed = delta["decisions_evaluated"]
        # Aftermath alone can count as exposure without needing a decision.
        population = int(sample["sampled_beavers"])
        exposed = int(sample["exposed_beavers"])
        require(population > 0 and ordinary + toxic <= delta["smoke_exposed_samples"] <= observed <= exposed <= population
                and exposed - observed <= int(sample["tainted_aftermath_cells"]),
                f"Invalid resident count at {tick}")
        require(not (delta["failed_decisions"] or delta["decisions_skipped_batch"] or delta["fire_heat_decisions_applied"]),
                f"Unexpected failure, budget skip or heat action at {tick}")
        require(observed == ordinary + toxic + delta["decisions_skipped_cooldown"] + delta["unsupported_decisions"],
                f"Unaccounted decisions at {tick}")
        added = ordinary + 2 * toxic
        require(delta["smoke_exposure_accumulated_samples"] == added, f"Wrong smoke dose at {tick}")
        # These trials release an active penalty once but decay one unit
        # on every clear observation until no dose remains.
        balance += added - delta["smoke_recovery_decays"]
        require(balance >= 0, f"Excess smoke recovery at {tick}")
        yield tick, balance


def check_saved_dose(previous, saved, sample, dispatch, expected):
    tick = sample["tick"]
    # Day 216 advances the fire clock by 0.6 per native tick. At phase
    # 0.6 or later another native tick could already have removed a body.
    if saved.phase < 6_000_000:
        require(len(list(positions(saved.residents, sample))) == int(sample["sampled_beavers"]),
                f"Smoke sample differs from saved population at {tick}")
    require(previous.records.keys() <= saved.records.keys()
            and len(saved.records) == int(dispatch["tracked_beavers"])
            and saved.dose == expected, f"Saved smoke history mismatch at {tick}")


def readings(log, start, end, player):
    prefix = "wildfire_timberborn_beaver_field_"
    if player:
        require(prefix + "behavior_dispatched " not in log and prefix + "exposure_sampled " not in log,
                "Unexpected diagnostic trace in player trial")
        steps = tick_samples(log, "SMOKE_STEP", start, end)
        require(all(row["dispatcher_enabled"] == row["living_only"] == "true" for row in steps), "Expected active living-resident dispatcher")
        return steps, steps

    require("SMOKE_STEP " not in log, "Unexpected player trace in diagnostic trial")
    samples = tick_samples(log, prefix + "exposure_sampled", start, end)
    dispatches = tick_samples(log, prefix + "behavior_dispatched", start, end)
    require(all(row["status"] == "dispatched" for row in dispatches), "Missed resident dispatch")
    return samples, dispatches


def audit_doses(folder, log, start, end):
    samples, dispatches = readings(log, start, end, (folder / "player-package.json").exists())
    opening = checkpoint(folder / "opening.timber", start)
    balances = dict(doses(samples, dispatches, opening.dose))
    saves = {start: opening}
    previous = opening
    saved_steps = sorted(folder.glob("fire-*.timber"), key=lambda path: int(path.stem[5:]))
    for path in [*saved_steps, folder / "end.timber"]:
        tick = end if path.stem == "end" else int(path.stem[5:])
        saved = checkpoint(path, tick)
        if tick == start:
            require(saved.records == opening.records, "Dose changed before the first dispatch")
            continue
        require(tick in balances and tick not in saves, f"Unexpected checkpoint at {tick}")
        index = tick - start - 1
        check_saved_dose(previous, saved, samples[index], dispatches[index], balances[tick])
        saves[tick] = saved
        previous = saved
    return samples, dispatches, saves
