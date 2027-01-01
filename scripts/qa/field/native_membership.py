"""Reconcile dispatch membership, native lifetime events and admitted material owners."""
from collections import defaultdict
import re

from body_counts import check_body_counts, serial_rechecks


def require(condition, message):
    if not condition:
        raise ValueError(message)


def quiet_refreshes(plans):
    """Count actual material refreshes that a create/delete-only listener would miss."""
    intervals = plans[1:]  # The opening snapshot establishes the listener's baseline.
    quiet = [row for row in intervals if not int(row["member_created"]) and not int(row["member_deleted"])]
    result = {"intervals": len(quiet)}
    for family in ("plants", "buildings", "piles"):
        key = "refreshed_" + family
        if not any(key in row for row in intervals):
            continue  # Older probes did not report every family.
        require(all(0 <= int(row.get(key, -1)) <= int(row["member_count"]) for row in intervals),
                "Incomplete or invalid refresh counts for " + family)
        counts = [int(row[key]) for row in quiet]
        result[family] = {"intervals": sum(n > 0 for n in counts), "rows": sum(counts)}
    return result


def membership(plans):
    """Distinguish native lifetime events from changes in admitted fire owners."""
    check_body_counts(plans, membership=True)
    stats = defaultdict(int)
    families = defaultdict(int)
    grouped = any("member_changes" in p for p in plans)
    streaming = any("rechecked_streamed_plants" in p for p in plans)
    before = None
    for p in plans:
        seed = before is None
        require(p.get("member_seed") == str(seed), "Expected one opening membership sample")
        hits = int(p.get("rechecked_streamed_plants", "-1")) if streaming else 0
        count, created, deleted, added, removed, missed_a, missed_r, checked = (
            int(p.get(key, "-1")) for key in (
                "member_count", "member_created", "member_deleted", "member_added", "member_removed",
                "missed_added", "missed_removed", "native_rechecked_bodies"))
        if grouped:
            changes = [] if p.get("member_changes") == "none" else p.get("member_changes", "").split(",")
            require(all(re.fullmatch(r"[+-][A-Za-z]+", c) for c in changes) and
                    len(changes) == added + removed and sum(c.startswith("+") for c in changes) == added,
                    "Inconsistent membership families")
            for change in changes:
                families[change] += 1
        require(count >= 0 and 0 <= missed_a <= added and 0 <= missed_r <= removed and
                created >= added - missed_a and deleted >= removed - missed_r,
                "Inconsistent native membership events")
        reused = p.get("native_projection_reused")
        require(reused in ("True", "False") and 0 <= hits <= checked and
                (reused == "False" or checked + added + removed == 0),
                "Changed membership or second pass on a reused projection")
        if seed:
            require(created + deleted + added + removed + hits == 0, "Changes before the first observation")
            stats["opening"] = count
        else:
            require(removed <= before and count == before + added - removed, "Unbalanced fuel membership")
            stats["intervals"] += 1
            stats["changed"] += int(added + removed > 0)
            stats["notified"] += int(created + deleted > 0)
            stats["unannounced"] += int(missed_a + missed_r > 0)
            stats["eventOnly"] += int(created + deleted > 0 and added + removed == 0)
            stats["membershipRebuilds"] += int(p["layout_change"] == "Membership")
            if "native_rebuild_crop_pairs" in p:
                stats["rebuildCropPairs"] += int(p["native_rebuild_crop_pairs"])
            if "native_rebuild_tree_pairs" in p:
                stats["rebuildTreePairs"] += int(p["native_rebuild_tree_pairs"])
            stats["fallbackSteps"] += int(hits > 0)
            for key, n in (("created", created), ("deleted", deleted), ("added", added), ("removed", removed),
                           ("missedAdds", missed_a), ("missedRemovals", missed_r), ("fallbackHits", hits)):
                stats[key] += n
        before = count
    require(before is not None, "No membership readings")
    if grouped:
        stats["families"] = dict(families)
    if (serial := serial_rechecks(plans)) is not None:
        stats["serialRechecks"] = serial
    return dict(stats, closing=before, withoutLifetimeEvents=quiet_refreshes(plans))
