# Fire Bell shared intake and recovery — September 10, 2026

Source `67c34f7` retains valid pending offers for their intended employees and counts pending offers toward the bell's three-person limit. Source `6693cb8` fixes collection of already credited water after native withdrawal drains its river column. The final build passed **1,865 native tests, zero failures or skips**. All 45 installed files matched source/build hashes. Verification used macOS / Apple M2 Pro and Timberborn `1.1.2.4-52e959e-xsm`, normal launches without command-line arguments, and copied saves under one QA controller.

This report establishes bounded recruitment in a four-workplace fixture, finite shared-intake pickup, keeper interruption, unused-water return and persistence. **The four-workplace incident was not contained in time.** The original [single-worker positive](firebell-mobilization-live.md) still succeeds on the final build. Reaction timing across incident start ticks, routes and colony conditions remains an acceptance gate.

The subsequent [reaction-timing follow-up](fire-response-timing-live.md) diagnoses two-roll fuel exhaustion and verifies containment of this incident on `c16c66e`, plus an adverse starting phase and a matched unprotected loss. The results below retain their original build boundaries.

## Ordinary preparation and bounded recruitment

Starting from the previously staffed bell save, three additional ordinary Lumberjack Flags were placed and built through native controls. An initial orientation faced their entrances away from the existing path; those new copied-world sites were removed and rebuilt facing the path. The final flags at native `(25,22,4)`, `(25,21,4)` and `(25,20,4)` have `Cw90` orientation. Native builders completed construction, native staffing assigned employees, and each workplace was opted in through its checkbox. No command assigned workers or finished construction.

`QA-FireBell-TeamConsenting936` records four finished, consenting flags with four workers running their respective `WaitInsideIdlyWorkplaceBehavior`. Its SHA-256 is `b9eb571e3af0d4276f8f7b4c00cec47db8266f8c5eebfc525d4b26d614479206`. A separate copy removed the empty, unreferenced legacy QA intake and seeded only ground-cell 21023 from 4872 to 13224, as in the earlier single-worker incident. `QA-FireBell-TeamIncident936` has SHA-256 `fd5ca11b5c10cedd29cf5c9aff4117e184f905071e8c1e03e8fe6e119db0e2ca`. This is controlled ignition, not natural-ignition proof.

At `QA-FireBell-TeamOutbound940`, three employees were running native borrowed-duty executors and the fourth remained at work. All three selected one automatically created intake at `(30,14,2)`, with working shore `(30.5,3,13.5)` in Unity coordinates. The native bell panel showed `Responding: 3/3`. Explicit QA admissions remained disabled and no QA offer or source-creation command was used. The final build's tick-945 checkpoint also has three active employees and the fourth at work.

The implementation preserves pending offers while their employee, authorization, geometry, target, source access and return storage remain valid. Acceptance still checks current native work eligibility. A pending offer is counted with active responders before preparing another. This removes unconditional half-second offer replacement and bounds intake preparation. The fixture verifies one intake throughout the corrected run; competing bells, larger populations and worker-fairness behavior remain separate tests.

## Reproduced withdrawal/credit defect

The first team run sent three volunteers but two turned back before filling. An unchanged repeat sent all three back without a bucket. Targeted diagnostic builds distinguished source refusal from native arrival, path and actor-eligibility failures. At refusal, all affected actors had reached the exact dry shore; input/shore terrain and floor identity, contamination, navigation and owned-source readiness remained valid. Only the sampled river cell was no longer underwater.

`QA-FireBell-DryCredit945` nevertheless held **0.280022532 clean native water** in the intake, with no contamination or ownership taint. The native Water-good converter requires **0.2** per bucket. The withdrawal had drained the shallow sampled column before collection, and both the trip's source check and intake capture incorrectly required the river cell to remain wet. This stranded usable credited water.

The regression uses the actual installed `ThreadSafeWaterMap`, `WaterInput`, credit contract and native inventory accounting. It reproduced refusal of a full credited bucket on a dry column before the fix. The correction separates dry, valid working access from river availability. Intake capture accepts either a clean wet column or an already credited full quantum. Post-debit identity validation does not demand that a full quantum remain after it has just been spent. An empty or sub-quantum dry intake cannot create a bucket; current contaminated water remains outside this clean-only policy. Waiting actors retain their existing bounded trip timeout. No second water balance or rounded-up credit was introduced.

All temporary diagnostic code was removed. The final native suite includes five new regression/admission cases, including exact residual preservation, no new demand when filling from dry credited stock, refusal of insufficient dry credit and refusal of contaminated live water.

## Corrected native run and recovery

`QA-FireBell-FixedStart936` matches the earlier team start in all 115,000 packed fire cells. At `QA-FireBell-FixedLoaded945`, one worker carried Water and two waited for credit at the shared source; the fourth remained at work. By the tick-950 status observation, all three had collected one native Water good and entered independent return behavior because the target had burned out. Some returns completed during the native save fence, so the status receipt and subsequent save are distinct observations.

The pine was dead with zero yield by `QA-FireBell-FixedOutcome950`. All advance logs reported no positive Water application. This is a failed containment outcome, despite successful pickup; three mobilized workers do not yet guarantee a useful response in this scene.

By `QA-FireBell-FixedRecovered960`, all four employees were back in their original native workplace behaviors, all response equipment was empty and no return assignment remained. Total inventory/carried Water rose from 297 to 300: the three collected, unused goods were deposited. The single intake retained **0.0800225** clean native water, untainted. No fluid mass-balance claim beyond these observed native quantities is made.

Reloading the exact recovered checkpoint produced `QA-FireBell-FixedReload960`, preserving all fire fields, every nonempty native inventory goods list, and the complete intake identity/credit record exactly. This includes the fractional credit left after three full bucket conversions.

## Keeper interruption and original positive regression

On `67c34f7`, the keeper-interruption trial disabled the bell through its native pause control at tick 945 while Ibuax carried a bucket toward the still-burning target. `QA-FireBell-KeeperDisabled945` records cancellation true with the bucket intact. By `QA-FireBell-KeeperRecovered955`, the return tank had received exactly one Water, total Water remained 298, and Ibuax had resumed ordinary work. No positive suppression was recorded. The other two workers had already aborted because of the credit defect; this observation proves interruption of the one loaded trip, not three simultaneous keeper-canceled pickups.

Finally, `6693cb8` replayed the unchanged single-worker tick-841 incident. Suppression was accepted at tick 851; `QA-FireBell-SingleRegression864` has the pine alive, two-log yield, fuel 8 in all three cells, ground water 2 and no fire. Total native Water is 297 and the original worker has resumed normal employment. The earlier positive is preserved, while the newer tick-936 scene exposes the broader timing limit.

## Evidence and next acceptance work

Local evidence is in `qa-evidence/firebell-offer-lifecycle-2026-09-10/`: fixture recipe, deployment hashes, 1,860-test offer result, failing dry-credit regression and 1,865-test final result, exclusive native-save receipts, full Player logs, diagnostic patches and native IL, status receipts, and `compare.py` / `comparison.json` with 22 passing bounded claims. The final complete Player log has no exception, dispatch failure or mobilization failure. The game was closed and the QA controller lock released.

Next, measure and improve reaction timing across starting ticks and native routes rather than treating the earlier positive as general balance proof. Also retain the open gates for competing bells, busy/critical-worker fairness, source construction replacement, full or missing return storage, elevated/repeated targeting, stored-water policy, player feedback/visuals, prevention/natural ignition, performance and clean two-faction package acceptance.
