# Smoke effects: native mutation and actor history completion

The installed Worker.Tick reads WorkingSpeed from the beaver’s BonusManager. A one-off write to the worker property was replaced on its next tick. The adapter now applies a negative native bonus. It records the original multiplier when the reaction begins, takes half for coughing and a further quarter for choking, and removes only its own contribution on recovery. Other bonuses can change during the episode.

The adapter reads the worker and its bonus manager before status changes and again after callbacks. Residents without a Worker can show a status. A missing StatusSubject does not prevent a worker slowdown. The respiratory check excludes deposited ash alone and releases smoke effects when the air clears even beside a fire. The underlying proximity and contamination observations remain available.

A native toggle or bonus callback can throw after writing. The adapter records what it submitted before attempting the bonus mutation. Incomplete native delivery blocks saving and further dispatch via the resource guard. A failure before any native call leaves earlier completed actors saveable. Teardown attempts to release each remaining penalty once. The saved history carries dose, action, exposure and cooldown. On world initialization the adapter reattaches the status and bonus for each live, still-exposed coughing or choking resident. An optional `SmokeBaselinesV1` field in the WildfireRuntime singleton holds the original scale of each active work penalty. The adapter applies that contribution to the restored native bonus manager. Older saves and residents that previously lacked a Worker use the current native multiplier. Missing residents and recovering history with a residual dose receive no new effect. Restoration spends no action budget and leaves dose, notifications and cooldown untouched. A failed subscriber enters normal initialization cleanup.

Managed tests use the installed bonus implementation, worker tick and status events. They check non-compounding escalation, additive changes in both directions, recovery, missing actors, failed subscribers and teardown. A worker supplied without a Unity animator sets its speed before the expected missing-animator failure. Live observations separately verify the running game.

The [threshold replay](../../tests/Wildfire.Timberborn.Tests/NativeRuntimeSmokeDeliveryTests.cs) restores resident history just before the eighth smoke dose or the first clean observation. A worker starts at 1.2 and gains an independent 0.125 after loading. Choking must leave 0.425 and recovery must restore 1.325. Repeat each transition with a subscriber throwing after the bonus changes. The previous history must survive, with no new warning, save or further dispatch allowed. Teardown must leave 1.325 in all four cases. The replay uses scripted field observations and the installed bonus manager. It checks save admission without writing a colony.

The [deletion replay](../../tests/Wildfire.Timberborn.Tests/NativeSmokeDeletionTests.cs) gives two workers smoke penalties. Delete one through Timberborn’s entity component and event bus, then clear the world. Mac .242 still called both the deleted worker’s bonus and status subscribers. The listener now drops both references on deletion. The surviving worker must still recover. Repeat after recovery, when only registered statuses remain. A deletion inside an onset or recovery callback must still stop delivery and preserve the prior history. These tests omit rendering and Unity object destruction.

### An independent bonus changes before saving

The [wellbeing replay](../../tests/Wildfire.Timberborn.Tests/NativeSmokeWellbeingTests.cs) uses the installed adult WorkingSpeed blueprint, WellbeingTierService and WellbeingTierManager. Start at wellbeing 5 with a speed multiplier of 1.2. After the seventh dose, supply a new score to the native bonus update. Encode and decode the resident history. On a second worker, let the native post-load callback apply the new tier, then restore smoke. Compare against the uninterrupted worker. This managed replay against Mac .244 supplies the score and load order. It does not simulate the needs that cause a score change.

| Wellbeing at save | Coughing, live / restored | Choking, live / restored | Clear, both |
|---|---|---|---|
| 5 | 0.60 / 0.60 | 0.30 / 0.30 | 1.20 |
| 10 | 0.80 / 0.70 | 0.50 / 0.35 | 1.40 |
| 4 | 0.40 / 0.50 | 0.10 / 0.25 | 1.00 |

On .244 the uninterrupted penalty kept its original 1.2 baseline. Reloading recomputed the penalty from the new native multiplier. The table records that defect. The regression now requires equal working speed at both severities for all three scores, equal histories and full recovery.

**Mac .244 settlement reproduction.** In a disposable day 216 Iron Teeth grove, a private observer spent the coughing adult’s remaining Campfire and Kohlrabi points through native instant effects at step 602. Wellbeing fell from 6 to 4 without a critical need. The multiplier went from 1.2 to 0.6 at 600, 0.4 at 602 and 0.1 at 606. At 607 the adult had dose 8. Reopening that checkpoint gave 0.25 with the same wellbeing, dose and last decision. Both branches recovered to 1.0. Clean air arrived at 663 in the uninterrupted branch and 664 after reopening. The intervention establishes the reload defect under a controlled change of tier. It does not establish how often a tier changes during a fire.

**Save contract.** Keep the original scale through escalation. An individual penalty ends on recovery or deletion. Never write the worker’s current total back to Timberborn. The [companion field](../../src/Wildfire.Timberborn/Beavers/SmokeBaselines.cs) leaves the existing history rows intact and disappears with the last penalty. Match all supplied IDs to active smoke histories before the first native write. Preserve the original field alongside the original snapshot during preparation or failed initialization. The [native persistence tests](../../tests/Wildfire.Timberborn.Tests/NativeSmokePersistenceTests.cs) include two workers clamped at 0.05 through two restarts. Adding an independent bonus reveals two different contributions, then clean air releases both exactly once.

**Candidate replay.** Two more disposable runs used the revised player assemblies and .244 resources. With the same supplied tier change, the saved scale was 1.2 at 607 and 637. The reopened bonus measured 0.10 for 95 native readings, then 1.00 for 97. The uninterrupted and restored values differed by less than 0.000001 while choking. The Worker started at its native default for one reading and followed the bonus on the next. The scale was absent after recovery. Each restart preserved its own complete WildfireRuntime and Warden cargo at opening. Across the two restarts all eight sets of saved resident histories matched. Separate grove setups created distinct station IDs and the colonies differed in population at dawn.

The ordinary [restart audit](../../scripts/qa/season/breathing.py) expects an unchanged wellbeing tier with speeds of 0.30 and 1.20. The private .244 observer lacked its per-step log and the candidate deliberately changed the tier. Keep the ordinary assertions for the unchanged grove. For the changed tier, compare each native reading against the last completed action, check every saved dose against the census and require 0.10 until release and 1.00 afterward. The candidate passed those checks over 376 fire steps and 7,653 observations. The Warden delivered five more sprays and refilled to five.

### Deletion and restart checks

Check both sides of the first native write. A status callback on one worker can remove a later worker after positions have been sampled. Mac .243 stopped processing the batch at the missing worker. In the managed runtime replay, marking the second of 65 workers dead during the first cough left only one completed reaction. The adapter now reports an unavailable actor as unsupported before delivery. The other 64 workers receive their slowdowns and cough signals, with one combined warning. A three-worker replay deletes the middle worker through the native event bus during both onset and recovery. The last worker must still receive or release the penalty, while the deleted worker keeps the previous saved history and receives no callbacks.

These replays use a one-sample cough threshold and inject removal. They do not establish the frequency of a death during another worker’s callback in a settlement. A broken bonus lookup on a living worker remains an error. Losing the actor during its own status change still blocks saving and further delivery.

Timberborn [notifies listeners](../../tests/Wildfire.Timberborn.Tests/NativeStatusRegistrationTests.cs) when registering each inactive status, before activating the first warning. A listener can also kill, unregister or delete a worker while clearing a cough. The [transition tests](../../tests/Wildfire.Timberborn.Tests/NativeSmokeDeletionTests.cs) require the same living resident before activating choking. The teardown tests also cover one bonus release deleting another worker.

The Iron Teeth restart below also ran with the revised adapter and the same .241 resources. The source checkpoint matched byte for byte. All 30 Warden readings matched the earlier .241 control. Across eight saves the fire and airborne fields, smoke histories, water totals, population counts and Warden cargo matched. The bonus followed the same 95 slowed and 97 recovered readings. This exercises the native service wiring and recovery. The deletion cases use the managed fixtures above.

A separate .NET 10 timing check released 512 existing penalties together. With tiered compilation disabled, four interleaved runs per build measured 72 releases each after warmup. The median of run medians was 0.233 ms on .242 and 0.232 ms with the change. Both allocated 28,824 bytes per batch. This includes dispatch, installed bonus and status code and counting callbacks. It excludes rendering, real UI subscribers and field sampling. Use a populated colony for frame timing.

## December 23 · Choking through a packaged restart

Two disposable copies of the day 216 Iron Teeth [tainted grove](../../scripts/qa/season/README.md) reopened at fire step 607 on Mac Experimental 1.1.2.9. Both used the parent’s public .241 kit, including the exact compute and effects bundles. The native day fraction reopened one tick earlier. The saved Wildfire runtime and Warden cargo matched the parent.

| Observation | Result |
|---|---|
| Saved worker | Choking, dose 8, last decision 606. Still 8 at step 608. First new dose at 609. |
| Native bonus | 0.3 for 95 consecutive native readings, then 1.2 for 97. |
| Worker multiplier | Native default 1.0 on the first reading, 0.3 for 94, then 1.2 for 97. |
| Recovery | The penalty lifted at 664. The colony still held two units of dose at 707. The balance reached zero at 709. |

The player omits routine dispatch logs. The original audit mistook a missing recovery event for a bonus mismatch. A private census independently reconciled the bonus against the saved actor and completed fire steps. The [packaged observer](../../scripts/qa/season/SmokeStepWatch.cs) now records the counters needed for that check only on the named worker restart. The older diagnostic replay still catches the [three-tick gap](https://github.com/Ustice/Timberborn-Wildfire/blob/0aa83594169746975fa3d6d858bdb9e1adab1236/docs/qa/settlement-season.md#reloading-at-step-607).

The runs covered 376 dispatches and 7,653 resident observations each through dawn. All resident histories and Warden cargo matched at each checkpoint. At step 807 two new oaks at the same positions had different native identifiers across runs. The five simulation planes still matched at 807, 957 and dawn. The Warden delivered five more sprays and refilled to five by dawn. An offline replay through both .241 and .242 reproduced the first run’s actor histories and dispatch counters from the same observations. This checks the dispatcher independently of live movement and sampling. The colony never reached the 64-decision budget. Work output during the first native tick remains unmeasured.

## Historical evidence for the previous worker setter

## Actual native and runtime regression evidence

Baseline `fb57b86` / original native adapter:

- Actual installed Worker getter starts at 1; its actual setter writes .5 and then throws because the supplied fixture has no CharacterAnimator. Getter afterwards is .5. This proves native mutation before an animation-dependency failure, not a real animator subscriber or Unity animation callback.
- Actual native StatusToggle.Activate changes IsActive to true and then throws a supplied StatusToggled subscriber exception. Deactivate changes it to false and throws the same exception. Both exact callback cutpoints execute on supplied native managed objects.
- The first six source regressions produced **4 failures / 2 passes**: speed/application failures lacked incomplete classification; ordinary recovery swallowed the callback failure; completed-prefix preflight and final-summary controls already passed.
- Counterfactual removal of only the Runtime typed rethrow produced **2 failures / 4 passes**: the actual native callback was swallowed, or a failing warning replaced its cause. Restoring the rethrow preserves the native cause and blocks real runtime save/continuation.
- Tests invoke actual Runtime.DispatchFireUpdate, native speed/status adapter and dispatcher, with scripted simulator/position/visual observations. They verify reentrant Save refusal during the callback, subsequent save/dispatch refusal after incomplete application/recovery, A-complete/B-preflight-safe behavior, preserved prior history on failed recovery, optional component no-ops, and final summary/player-alert failures with both working and throwing warning logs.

Final Release native suite after the callback-order correction: **1,535 passed, 0 failed, 0 skipped**. The build reported no warnings or errors.

The old source-string teardown test was replaced with an executed native deactivation callback during explicit Clear. The original mutable callback fixture remains supplied test state; no Unity GameObject liveness, floating-status UI, animation, full beaver prefab, game save load or live colony behavior is claimed. No engine, game, Steam, deployment or desktop action was performed for this source slice.

Artifacts: `/tmp/wildfire-smoke-native-failure-audit/` contains original native setter/status results, native IL, hashes, `red.log`, `runtime-counterfactual-red.log`, focused green and `full-native.log`. Native WorkSystem SHA-256 is `e1b32c9b6c2c97223c9e3ca1d95c60e72f2afe7aa276175f5819b810fc69ca7e`; full dependency/probe hashes are in `hashes.json`.

## Callback ordering review correction

Review of `48bfe05` found that its preflight speed/original/restore values were reused after native status callbacks, changing the original ordering. Three regressions against that commit all failed. A follow-up retains preflight reads but rereads the current Worker, current multiplier and cached original after status registration/activation/deactivation, inside the incomplete-native-delivery boundary. It also verifies that the native registry still resolves the same actor before accessing its current Worker.

The executed actual StatusToggle subscriber sets the supplied native Worker's backing field. With an existing baseline of 1 and a callback lowering current speed to .2, smoke preserves .2. Without a cached baseline, the original semantics cache the post-callback .2 and apply factor .5, producing .1. Both actual native setters then reach the documented missing-animator failure, allowing exact written-value assertions. During recovery, a callback raising .5 to .8 now prevents restoring 1 and returns Applied, retaining .8. A fourth case removes the actor from the actual supplied registry during the status event; no stale worker speed write occurs and history remains unpublished.

This proves ordering around actual native status events and supplied callback mutations. It does not claim a complete native animator, actual GameObject deletion, or arbitrary third-party lifecycle behavior. Artifacts `callback-order-red.log` (3 failures), `callback-order-green.log`, and `callback-order-full-native.log` preserve this review-driven correction separately from the original evidence. The original commits were not rewritten.
