"""Native ownership shared by ordinary ash harvests and interrupted returns."""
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


def clean_trip(worker, components):
    """Read an active clean gathering job, including its native ownership."""
    job = components.get("Wildfire.AshHarvestExecutor")
    if job is None:
        require(components.get("BehaviorManager", {}).get("RunningExecutorId") != "AshHarvestExecutor",
                "Native ash executor has no saved job")
        return None

    check_owner(worker, components)
    require(job.get("AshContamination", 0) == 0, "Expected a fertile ash reservation")
    require(job["Phase"] in (1, 2, 3, 4, 5), "Invalid active harvest phase")
    check_load(components, "FertileAsh", job["Workplace"] + ":Wildfire.FertileAshOutput",
               carrying=job["Phase"] >= 4)
    return job
