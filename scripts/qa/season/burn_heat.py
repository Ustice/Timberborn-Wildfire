"""Compare the heat released on a successful fuel roll at the ordinary clock."""
from pathlib import Path
import sys

from check import Reading, digest, require
from incident import PINE
from wetness import measure, prepared_replay

# Vary only the unconditional component first. Include low fuel weights
# because each effective fuel band can shift the rounded heat increment.
CASES = [(base, 5) for base in range(5, -1, -1)] + [(4, 2), (3, 3), (2, 2)]


def summary(outcome):
    return (len(outcome.landed), outcome.first_spread, outcome.peak, outcome.columns,
            outcome.burning_steps, outcome.spent, outcome.remaining)


def run(action, parent, folder):
    plan, excluded = prepared_replay(action, parent, folder, full_fire_check=False)
    instructions = folder/"burn-heat"
    expected = "".join(f"{base} {weight}\n" for base, weight in CASES)
    if action == "prepare":
        with instructions.open("x") as stream:
            stream.write(expected)
        return
    require(instructions.read_text() == expected, "Changed cases")
    require((folder/"recorded.hits").read_text() == (folder/"bucket-plan").read_text() and
            not (folder/"dry.hits").read_text(), "Different control deliveries")
    for tag, baseline in (("alone", "dry"), ("crew", "recorded")):
        for ext in ("bin", "hits"):
            require(digest(folder/f"heat-5-5-{tag}.{ext}") == digest(folder/f"{baseline}.{ext}"),
                    "Control parameters did not repeat")
    initial = Reading(parent/PINE.checkpoints[0]).cells
    print("base weight | hits first-spread peak columns burning-steps fuel left-burning | with recorded pours")
    for base, weight in CASES:
        name = f"heat-{base}-{weight}"
        alone = summary(measure(name+"-alone", folder, initial, {}, excluded))
        crew = summary(measure(name+"-crew", folder, initial, plan, excluded))
        print(base, weight, alone, crew)


if __name__ == "__main__":
    run(sys.argv[1], Path(sys.argv[2]), Path(sys.argv[3]))
