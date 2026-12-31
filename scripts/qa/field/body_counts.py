"""Reconcile projection statistics with the final set of material owners."""


def projection_kind(row):
    """A retained projection can replace body facts without rebuilding membership."""
    reused = row.get("native_projection_reused")
    refreshed = int(row.get("native_refreshed_bodies", -1))
    expected = int(row.get("native_bodies_built", -1)) if reused == "True" else 0
    if reused not in ("True", "False") or refreshed < 0 or refreshed != expected:
        raise ValueError(f"Inconsistent native refresh accounting at tick {row.get('tick')}")
    if reused == "False":
        return "rebuild"
    return "refresh" if refreshed else "match"


def confirmed_bindings(rows):
    """Only reused bodies in a guarded rebuild can confirm a binding after planning."""
    recorded = any("native_confirmed_bodies" in row for row in rows)
    total = 0
    for row in rows:
        mixed = row.get("native_mixed_plan") == "True"
        reused = int(row.get("native_bodies_reused", -1)) if mixed else 0
        if mixed and (reused <= 0 or row.get("native_pure_plan") != "True"
                      or row.get("native_projection_reused") != "False"):
            raise ValueError(f"Invalid mixed capture at tick {row.get('tick')}")
        if recorded:
            count = int(row.get("native_confirmed_bodies", -1))
            if not 0 <= count <= reused:
                raise ValueError(f"Invalid number of confirmed mixed bindings at tick {row.get('tick')}")
            total += count
    return total if recorded else None


def check_body_counts(rows, *, membership=False):
    confirmed_bindings(rows)
    refreshes = any("native_refreshed_bodies" in row for row in rows)
    # Early tree traces had checks without pair counts. Crop checks and
    # pairs arrived together, after tree pairing was already recorded.
    crops = any("checked_crops" in row or "native_rebuild_crop_pairs" in row for row in rows)
    families = []
    if crops or any("native_rebuild_tree_pairs" in row for row in rows):
        families.append("tree")
    if crops:
        families.append("crop")
    admitted = bool(families) or any("native_admitted_bodies" in row for row in rows)
    for row in rows:
        if refreshes:
            projection_kind(row)
        if not admitted:
            continue  # Older recordings counted excluded tree remnants on rebuilds.
        total = int(row.get("native_admitted_bodies", -1))
        reused = int(row.get("native_bodies_reused", -1))
        built = int(row.get("native_bodies_built", -1))
        prefix = int(row.get("native_checked_prefix", 0))
        rechecked = int(row.get("native_rechecked_bodies", 0))
        if min(reused, built, prefix, rechecked) < 0 or reused + built != total or prefix + rechecked > reused:
            raise ValueError(f"Inconsistent admitted body counts at tick {row.get('tick')}")
        if membership and total != int(row.get("member_count", -1)):
            raise ValueError(f"Body count differs from native membership at tick {row.get('tick')}")

        # Each aligned body can supply one lifecycle observation, of one family.
        aligned = prefix + rechecked if row.get("native_projection_reused") == "False" else 0
        for family in families:
            paired = int(row.get(f"native_rebuild_{family}_pairs", -1))
            checked = int(row.get(f"checked_{family}s", -1))
            if not 0 <= paired <= min(checked, aligned):
                raise ValueError(f"Inconsistent {family} pairing count at tick {row.get('tick')}")
            aligned -= paired


def serial_rechecks(rows):
    """Count surviving owners rechecked on steps with no binding ranges at all."""
    keys = ("native_left", "native_right", "native_middle")
    if not any(key in row for row in rows for key in keys):
        return None  # Older recordings do not distinguish serial walks.
    steps = bodies = peak = 0
    tick = None
    for row in rows:
        spans = (row.get("native_left"), row.get("native_right"))
        if "native_middle" in row:
            spans += (row["native_middle"],)
        if spans != ("-", "-"):
            if not all(span and span != "-" for span in spans):
                raise ValueError(f"Incomplete binding ranges at tick {row.get('tick')}")
            continue
        count = int(row["native_rechecked_bodies"])
        if count:
            steps += 1
            bodies += count
            if count > peak:
                peak, tick = count, int(row["tick"])
    return dict(steps=steps, bodies=bodies, peakBodies=peak, peakTick=tick)
