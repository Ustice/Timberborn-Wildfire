"""Compare the paid tower street with what workers encountered after loading."""
from check import require
from mist_cloud import AREA, STREET, street_ash


def saved_street(field):
    # These two fixtures have no fire, ground smoke or active source at either
    # checkpoint. Any remaining head-height smoke came from the grade-five dose.
    plumes = []
    wet = []
    for foot in STREET:
        head = foot + AREA
        source = field.air[foot] & (1 << 15)
        require(not source and (field.air[foot] >> 3) & 7 == 0, "Unexpected source or smoke underfoot")
        for cell in (foot, head):
            require(field.cells[cell] & 0xe0f0 == 0, "Unexpected fire on the mist street")
            wet.append((field.cells[cell] >> 10) & 3)
        smoke = (field.air[head] >> 3) & 7
        require(not smoke or (field.air[head] >> 6) & 7 == 5, "Wrong overhead smoke grade")
        plumes.append(smoke)
    return street_ash(field.air), wet, plumes


def quiet_street(rows, before, after, *, legacy=False):
    """No injection or gathering. The residual single bands dissipate in one step."""
    piles, wet, smoke = saved_street(before)
    require(max(smoke) <= 1 and saved_street(after) == (piles, wet, [0] * len(STREET)),
            "Ash, wetness or residual smoke changed on the wrong path")
    for i, row in enumerate(rows):
        require(row["present"] == "True" and int(row["ash"]) == sum(piles) and int(row["wet"]) == sum(wet),
                "Unstaffed tower or unexpected change to the quiet street")
        require(row["foot"] == row["sources"] == "0" and int(row["smoke"]) == (0 if i else sum(smoke)),
                "Unexpected smoke while the saved cloud expired")
        if legacy:
            continue
        require(row.get("revision") == row.get("completed") == str(i) and row.get("dose") == "0"
                and row.get("bands", "0") == "0", "Unexpected step or pulse during reload")
        expected = ",".join("3" if i == 0 and n else "0" for n in smoke)
        require(row.get("road") == expected, "Wrong hazardous path during reload")


def shift_street(rows, before, after):
    """A new plume can deposit ash. Check the two clear endpoints independently."""
    for row, field in ((rows[0], before), (rows[-1], after)):
        piles, wet, smoke = saved_street(field)
        require(not any(smoke) and int(row["ash"]) == sum(piles) and int(row["wet"]) == sum(wet),
                "Shift reading differs from saved street")
    for i, row in enumerate(rows):
        hazards = row.get("road", "").split(",")
        require(len(hazards) == len(STREET) and set(hazards) <= {"0", "3"}, "Wrong shift hazards")
        # The first two pulses cover all six paths. Later wind can move
        # smoke off the street. Each hazardous path holds 1 to 7 bands.
        tainted = hazards.count("3")
        require(row["foot"] == "0" and tainted <= int(row["smoke"]) <= 7 * tainted,
                "Smoke disagrees with hazardous paths")
        if i in (1, 7):
            require(tainted == len(STREET), "Incomplete off-duty smoke challenge")
