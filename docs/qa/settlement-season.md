# Settlement regression guide

Pick a replay that exercises the change. The [observer guide](../../scripts/qa/season/README.md)
has the commands and fixture requirements. Use copies of the same settlement for comparisons.
Keep the package, starting save, speed and capture settings matched except for the variable under test.

## Fire and smoke

| Question | Replay | What to check |
| --- | --- | --- |
| Can fire clear Thorns? | [Reserved demolition](../../scripts/qa/season/README.md#lose-a-marked-obstacle-during-demolition) and a planned burn on dry brush | Keep the obstacle and job through one lost band and a reload. Check job release and both soil barriers after the final band. Leave a separate patch as a control. |
| Did the ignition rule change? | [Dry day and restart](../../scripts/qa/season/README.md#follow-one-drought-ignition) | Compare the eligible sources, roll and first burning cell. Reloading a burning tree must not roll again. |
| Does a Warden prevent spread? | [Waterfalls](../../scripts/qa/season/README.md#how-much-forest-did-the-warden-save) | Pair the same alarm with a waiting Warden and a paused station. Compare first water, first spread and original pines that lost their log yield by dawn. |
| What can a firebreak stop? | [Lakes](../../scripts/qa/season/README.md#compare-a-break-in-the-lakes-grove) and [raised terrain](../../scripts/qa/season/README.md#compare-clearing-and-raised-terrain) | Check linked fuel in the review, then measure spread. Compare smoke and fire separately. |
| Can a second fire interrupt a return? | [Two fires](../../scripts/qa/season/README.md#two-fires-in-one-workday) | Follow the worker, remaining charge and new target. Distinguish a reused charge from a refill. |
| Can Folktails clear a working street? | [Misting Tower](../../scripts/qa/season/README.md#folktails-misting-tower) | Compare smoke at worker height across repeated sprays, water exhaustion, interrupted staffing and reload. Account for the water used. |
| Where does Iron Teeth smoke go? | [Smoke Fan](../../scripts/qa/season/README.md#iron-teeth-smoke-fan) | Compare inlet, outlet and neighboring paths under crosswind. Interrupt shaft power and reload. Check for hazards downstream. |
| Did the visible plume change or the exposure itself? | [Smoke and update spacing](../../scripts/qa/season/README.md#smoke-in-the-oak-fire-and-update-spacing) | Compare the committed field and worker exposure independently of the camera, cutaway and visual intensity. |

## Work, supplies and recovery

- **Warden supplies.** Reload with foam booked while smoke blocks the water route.
  Check that both deliveries appear when the route clears. Each stock row should change
  only on unloading. The remaining delivery should stay visible through a shift change.
- **Volunteer water.** Compare [shore trips](../../scripts/qa/season/README.md#reload-while-two-shore-buckets-are-in-transit)
  with [tank refusal](../../scripts/qa/season/README.md#reload-while-all-four-tanks-refuse-water).
  Follow one unit from its source through pickup, throw or return. Count water still in transit.
  A missing destination must not erase the cargo.
- **Ash.** [Interrupt two gatherers](../../scripts/qa/season/README.md#interrupt-two-gatherers-at-one-flag)
  on opposite sides of pickup. Check the deposit, grade, reservation and native hands before
  and after reload. Repeat with a full or [demolished flag](../../scripts/qa/season/README.md#demolish-a-flag-before-the-gatherer-returns).
- **Runoff.** [Use stacked water](../../scripts/qa/season/README.md#save-during-runoff-above-another-river)
  to check which surface loses ash and which water column receives contamination.
- **Fertilizer.** Follow [sowing](../../scripts/qa/season/README.md#sowing-a-marked-field)
  and [a closed destination](../../scripts/qa/season/README.md#warehouse-closes-during-a-fertilizer-return).
  Compare [growth on clean ash](ash-native-elapsed-growth.md) before and after reload.
  Normal harvest keeps the dose. Removing both the planting order and the last plant
  should clear the dose and restore the ground appearance.
- **Reconstruction.** Follow a [damaged warehouse district](../../scripts/qa/season/README.md#following-the-same-warehouse-district-through-recovery)
  through stock removal, a paid rebuild and the first working shift. Check access and support
  before placing the order.

## Interpreting a run

Compare the same committed step for state and inventory. A paused save tests persistence.
Continue through the next worker decision to test who actually owns the job.
For a hitch, use the [recorder-only comparison](../../scripts/qa/baseline/README.md)
on the same colony. Dense captures and diagnostic traces can change frame timing.

The [December measurements](https://github.com/Ustice/Timberborn-Wildfire/blob/0aa83594169746975fa3d6d858bdb9e1adab1236/docs/qa/settlement-season.md)
apply to the builds tested. To read them offline, use
`git show 0aa83594:docs/qa/settlement-season.md`.
