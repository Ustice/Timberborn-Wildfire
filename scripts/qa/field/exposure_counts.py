"""Exposure readings shared by the timing report and paired settlement checks."""
from typing import NamedTuple

EXPOSURE_EVENT = "wildfire_timberborn_beaver_field_exposure_sampled"


class ExposureCounts(NamedTuple):
    sampled: int
    exposed: int
    position_skips: int
    bounded_skips: int


def exposure_counts(row):
    counts = ExposureCounts(
        sampled=int(row.get("sampled_beavers", -1)),
        exposed=int(row.get("exposed_beavers", -1)),
        position_skips=int(row.get("skipped_no_position_api", -1)),
        bounded_skips=int(row.get("skipped_bounded_sampling", -1)))
    if row.get("available") != "true" or min(counts) < 0 or counts.exposed > counts.sampled:
        raise ValueError(f"Invalid exposure reading at tick {row['tick']}")
    return counts


def complete_exposure(row):
    counts = exposure_counts(row)
    if counts.position_skips or counts.bounded_skips:
        raise ValueError(f"Skipped residents at tick {row['tick']}")
    return counts
