"""Reconcile projection statistics with the final set of material owners."""


def check_body_counts(rows, *, membership=False):
    if not any("native_admitted_bodies" in row for row in rows):
        return  # Older recordings counted every read, including excluded tree remnants.
    for row in rows:
        total = int(row.get("native_admitted_bodies", -1))
        reused = int(row.get("native_bodies_reused", -1))
        built = int(row.get("native_bodies_built", -1))
        prefix = int(row.get("native_checked_prefix", 0))
        rechecked = int(row.get("native_rechecked_bodies", 0))
        if min(reused, built, prefix, rechecked) < 0 or reused + built != total or prefix + rechecked > reused:
            raise ValueError(f"Inconsistent admitted body counts at tick {row.get('tick')}")
        if membership and total != int(row.get("member_count", -1)):
            raise ValueError(f"Body count differs from native membership at tick {row.get('tick')}")
