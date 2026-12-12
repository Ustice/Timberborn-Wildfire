# Plan a burn

Use the Demolition menu in a normal settlement. Select a tree or drag across
several objects. Review the wind and nearby fuel, then choose Cancel or Light
fire. A wet base is skipped. A confirmed spark waits for the next fire step.
The normal fire rules determine what catches and what survives.

## Reproduce the comparison

Run one command at a time on the development Mac with Steam open and Unity
and Timberborn closed. Accept the usual mod prompt. The launcher uses the
shared QA lock, a checksum-pinned copy of the private settlement, release
assemblies with development QA off, current building data and the installed
Mac shaders. It restores the original mod before checking the local saves.

```sh
WILDFIRE_FIXED_BURN=1 bun scripts/qa/burn/play.ts allow
WILDFIRE_FIXED_BURN=1 bun scripts/qa/burn/play.ts corner
bun scripts/qa/burn/play.ts resume QA-Wildfire-…
```

Supply the trial ID from the completed allow run for resume. Without the
environment variable, allow and corner use ordinary weather and staffing.
Resume inherits its parent’s conditions. Keep every save and log private.

The fixed comparison postpones the next wind roll past the trial and pauses
the Fire Bell. The observer checks the real tool's selection callback and
native modal events. It bypasses mouse picking. It cancels, saves, confirms,
saves while still paused, then records the first and 120th fire steps.
Resume starts a new game process from the confirmed save without touching
the tool. The corner setup deletes just the two side neighbours via the
native entity service in the disposable world. One preparation step settles
material ownership before both tests. This fixture does not measure logging
labor or harvested wood.

## December 12, Timberborn 1.1.2.9 on Mac

The same pine received one conditional spark at the base. All crowns
were cold on the first step. The initial wind strength rounded to 37%.

| After 120 steps | Four pines | Two diagonal pines |
| --- | ---: | ---: |
| Adjacent fuel tiles at review | 3 | 1 |
| Downwind subset | 1 | 0 |
| New dead pines | 4 | 0 |
| Fuel spent in grove | 96 | 8 |
| Ash remaining across the field | 65 | 8 |
| Clean ash washed out | 3 | 0 |

The diagonal neighbour kept all 24 fuel units. The selected pine remained
alive with zero base fuel and eight units at each upper level. Death and
fuel depletion are distinct. The two absent neighbours were removed before
the burn. No test here establishes a general firebreak width or net profit.

A cold restart of the four-pine order matched all 165,000 fire cells and
165,000 transport entries at the first and final checks. With ordinary
weather and an active bell, the first step matched but the final run differed
in 17 fire cells and 111 transport entries. Both wind and native worker
timing varied. The fixed comparison isolates simulation replay under those
controls. No claim of identical whole settlements follows.

The first fixed run exposed an obsolete three-assembly check at step 59,
when ash reached water. Timberborn aborted the copied settlement. The fix
uses the shared release profiles before registering washout. The next run
and its restart both completed with three units removed and no added
contamination. These were clean deposits. A live contaminated dose on this
game version remains a separate test.
