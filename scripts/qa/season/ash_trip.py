"""Native ownership shared by ordinary ash harvests and interrupted returns."""
from ash_balance import ash_goods, has_ash_claim
from check import require


def check_owner(worker, components):
    manager = components.get("BehaviorManager", {})
    require(manager.get("RunningBehavior") == worker + ":AshHarvestBehavior" and
            manager.get("RunningExecutorId") == "AshHarvestExecutor" and
            manager.get("ReturnToBehavior") is False, "Gatherer lost control of the ash trip")


def check_load(components, good, inventory, *, carrying):
    unit = {"Good": good, "Amount": 1}
    cargo = components.get("GoodCarrier", {}).get("CarriedGood")
    expected = {"GoodAmount": unit, "Type": "Uncountable"} if carrying else None
    require(cargo == expected, "Wrong native ash cargo")
    if inventory is None:
        require("GoodReserver" not in components, "Kept invalid reservation")
        return
    reservation = {"CapacityReservation": {
        "Inventory": inventory, "GoodAmount": unit, "FixedAmount": True, "ConsumeGood": False,
    }}
    require(components.get("GoodReserver") == reservation, "Wrong ash reservation")


def check_carry_walk(worker, person):
    manager = person["BehaviorManager"]
    require(manager.get("ReturnToBehavior") is True and manager["RunningBehavior"] == worker + ":CarryRootBehavior" and
            manager["RunningExecutorId"] == "WalkToAccessibleExecutor", "Expected a native carry walk")


def worker_progress(components):
    return components["Character"]["Position"], components["BehaviorManager"]["RunningExecutorElapsedTime"]


def flag_trip(worker, components, good):
    """Read a harvest with a reserved slot at the original flag."""
    job = components.get("Wildfire.AshHarvestExecutor")
    if job is None:
        require(components.get("BehaviorManager", {}).get("RunningExecutorId") != "AshHarvestExecutor",
                "Native ash executor has no saved job")
        return None

    check_owner(worker, components)
    grade = job.get("AshContamination", 0)
    require(0 <= grade <= 7 and good == ("ContaminatedAsh" if grade else "FertileAsh"),
            "Unexpected ash reservation grade")
    require(job["Phase"] in (1, 2, 3, 4, 5), "Invalid active harvest phase")
    check_load(components, good, job["Workplace"] + ":Wildfire.FertileAshOutput",
               carrying=job["Phase"] >= 4)
    return job


def after_deposit(worker, components, flag, good):
    """A new approach may already own the next slot on the delivery tick."""
    require(not any(ash_goods(components)), "Unreleased cargo")
    job = flag_trip(worker, components, good)
    if job is None:
        require(not has_ash_claim(components), "Unreleased reservation")
    else:
        require(job["Phase"] == 1 and job["Workplace"] == flag, "Unexpected second job or reservation")
    return job
