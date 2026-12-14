# Timberborn Status Icon Design Language

This reference describes the palette, sub-icon, and symbol grammar visible in the exported Timberborn status icons.

## Color Patterns

### Red Ring, Tan Inner Background, Dark Foreground

Meaning: urgent active problem. The entity or site has a serious condition that needs attention while the affected subject remains visually readable.

Use for active hazards, shortages, conflicts, countdown hazards, and serious warnings where the entity is still represented as the main dark symbol.

Examples: `BuildingNeedsWater`, `FloodedBuilding`, `NotEnoughWater`, `NoUnemployed`, `OutOfHaulersRange`, `GenericError`, `UnstableCoreCountdown`.

### Red Ring, Dark Inner Background, Tan Foreground

Meaning: cannot function. The subject is blocked, disconnected, unpowered, incompatible, or otherwise unable to operate. The dark interior makes the entity feel shut down.

Use for incapacitated beavers, inoperable buildings, or any state where the entity cannot perform its normal role until resolved.

Examples: `EntranceBlocked`, `NoPower`, `UnconnectedBuilding`, `NonCompatibleVersion`, `LackOfNutrients`.

### Gold Ring, Tan Inner Background, Dark Foreground

Meaning: warning or impairment. The condition is concerning but less severe than red. The subject can usually still function.

Use for beavers or systems that are impaired but not fully disabled. This is a good fit for coughing and burned-but-mobile states.

Examples: `Injury`, `ChippedTeeth`, `OutOfEnergy`, `OutOfFuel`, `NothingToDo`, `Stranded`, `UnspecifiedGood`.

### Gold Ring, Dark Inner Background, Tan Foreground

Meaning: basic creature need. These are direct biological or need-meter statuses, usually personal creature conditions rather than building or system problems.

Use sparingly for fundamental beaver needs such as hunger, thirst, or exhaustion.

Examples: `Hunger`, `Thirst`, `Exhaustion`.

### Brown Ring, Dark Inner Background, Tan Foreground

Meaning: neutral mode or system state. These are usually descriptive or player-driven, not emergencies.

Use for pause, emptying, demolish, stopped, or mode-like behavior.

Examples: `ApiStopped`, `Demolish`, `Empty`, `Pause`.

### Black-Brown Ring, Tan Inner Background, Black Foreground

Meaning: terminal creature state.

Use for death-like final outcomes. Avoid this pattern for temporary incapacitation.

Example: `Death`.

### Green Ring, Yellow-Green Inner Background, Black Foreground

Meaning: positive result.

Use for unlocks, high scores, success, achievements, and beneficial statuses.

Examples: `NewFactionUnlocked`, `WellbeingHighscore`.

### Teal Ring, Tan Inner Background, Dark Foreground

Meaning: automation or special operational mode.

Use for automation states or unusual operating modes.

Example: `PausedByAutomation`.

## Sub-Icons

### Exclamation Bubble

Upper-right cream circle with a dark exclamation mark. Means active attention: warning, problem, blocker, or urgent condition.

### Question Bubble

Upper-right question mark. Means no target, confusion, stranded, or unresolved/unknown action.

### Pause Badge

Small pause bars. Means process or lifecycle is halted rather than simply missing something.

### Countdown Clock

Small clock. Means timed hazard or countdown modifier.

### Contamination Mini-Symbol

Small badwater or contamination mark. Adds contamination as the cause or modifier to the base problem.

### Bottom-Right Item Or Gear

Lower-right small mark. Means missing selected good, recipe, or production configuration.

### No Sub-Icon

Read the main symbol directly. Used for basic needs, modes, positives, and terminal states.

## Common Main Symbols

### Droplet

Liquids: water, badwater, contamination, thirst, or fluid problem.

### Pentagonal House Or Building

Building, structure, facility, or built object.

### Gear

Power, machinery, automation, mechanical dependency, or production system.

### Beaver Silhouette

Creature or beaver state. Native beaver icons use a simple dark shape, usually side-profile or hunched. Avoid detailed face, fur, or realistic anatomy.

### Zzz

Exhaustion, sleep, incapacitated tiredness, or low energy.

### Skull

Death or terminal state only. Avoid for temporary choking unless the state is lethal.

### Pause Bars

Paused, stopped, or inactive mode.

### Flame Or Heat Mark

Fire, burning, scorch, or heat damage. Pair with a building or beaver subject to clarify what is affected.

## Wildfire Status Mapping

### Coughing

Use `WildfireCoughingStatus`. It uses a gold ring, tan inner background, dark foreground, with optional exclamation. This means impaired beaver, still able to act.

### Choking

Use `WildfireChokingStatus`. The gold ring and tan field match coughing. A pair of lungs distinguishes the stronger slowdown from the coughing profile. This warning stays on the resident and takes priority while active. The beaver can still work and both effects clear in fresh air without treatment.

Render the 512 px sprite with `rsvg-convert scripts/art/choking.svg -o src/Wildfire.Timberborn/Data/Sprites/StatusIcons/WildfireChokingStatus.png`.

### Burned

Reserve the yellow paw (`WildfireBurnedStatus`) for a confirmed burn on the affected beaver. Its lifetime must follow that resident through movement and recovery. Proximity to heat, smoke exposure and damage to structures cannot establish an injury. The current game adapter has no burn injury delivery, so the paw remains unused. Native Injury, ChippedTeeth and BadwaterContamination all use gold rings. The ring alone cannot tell a player which conditions need treatment. In the installed 1.1.2.9 beaver need blueprints, Injury has a daily delta of +0.1 and prevents work. ChippedTeeth and BadwaterContamination have a daily delta of zero.

### Structural fire damage

Use `WildfireStructureDamageStatus` for lasting damage after heat subsides. Its red ring and split timber distinguish a repair problem from a resident’s paw or an active flame. Damaged platforms can still support a load. Keep the specific explanation on the structure. The vector source is [structure_damage.svg](../../scripts/art/structure_damage.svg).

### Burning

Use `WildfireBurningStatus` for unsafe heat at a structure. Its flame takes precedence over the damage marker until the site cools. A hot floodgate can remain open. Plain paths keep their priority heat warning on selection only. A line of floating flames over hot dirt reads as fire spreading along the road. Platforms and other structures retain their own warnings.

### Dead

Use Timberborn's native death status language unless `TWF-171` proves a Wildfire-specific death surface is required. Death is a terminal beaver state and should not reuse choking, burned, or burning icons.
