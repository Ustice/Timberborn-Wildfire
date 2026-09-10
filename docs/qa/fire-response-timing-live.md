# Gradual fuel loss and Fire Bell reaction timing — September 10, 2026

Source **`c16c66e`** changes an accepted fuel-loss event to consume one fuel band. Heat and flammability still affect the event's probability. The previous rule also multiplied the amount lost by burning intensity, allowing two rolls to exhaust an eight-fuel pine cell. The [four-workplace incident that previously failed](firebell-shared-intake-live.md) is now contained through normal Fire Bell recruitment, physical water collection and travel.

Verification used Timberborn `1.1.2.4-52e959e-xsm`, macOS / Apple M2 Pro, a rebuilt DevelopmentQA Release installation and copied saves under one controller. All **45 deployed files matched build/source hashes**, including newly built shader bundles. Timberborn was launched normally without command-line arguments.

## Controlled shader diagnosis

Licensed Unity `6000.3.6f1` executed the actual production native GPU backend with a synthetic isolated three-cell pine at the native cell indices 21023, 26023 and 31023. The initial ground cell was 13224; upper cells were 4872. Default parameters, seed zero and zero wind were held constant while only the initial dispatch tick changed. This fixture omits native consequences, worker travel, terrain and ambient world resampling; it measures shader fuel exhaustion, not a tree's native mortality timer.

The experiment covered 32 consecutive starting ticks, 825–856, plus 936 and a repeat of 841. The repeated case produced identical trajectories. Snapshot readback matched the replayed GPU deltas in every case.

| Initial tick | Previous fuel exhaustion, elapsed ticks | One-band fuel exhaustion, elapsed ticks |
| --- | ---: | ---: |
| 841 | 17 | 105 |
| 856 | 2 | 90 |
| 936 | 10 | 36 |

Across these specific replays, exhaustion changed from 2–32 ticks to 36–116 ticks. Consecutive phases are not independent random samples or a general balance estimate. The important failure is the two-tick extreme: a physical response cannot arrive in that interval. The longer uncontrolled burn is a material tradeoff requiring broader balance and performance checks.

The new actual-shader regression reproduced a seven-band loss in one tick before the change. It now verifies gradual loss under intense surrounding fire and forced fuel pressure, and verifies that unprotected material still exhausts. The full shader run passed 48 cases and exposed one ownership test's old three-to-zero fuel expectation. Updating that expectation to three-to-two preserved its identity/order assertions; that case and the new regression passed on rerun. All 49 unique shader cases therefore have passing execution evidence; the final targeted rerun was two passed, zero failed or skipped.

## Normal response and finite water

`QA-FireBell-Reaction936` is a byte-identical copy of `QA-FireBell-TeamIncident936` (SHA-256 `fd5ca11b5c10cedd29cf5c9aff4117e184f905071e8c1e03e8fe6e119db0e2ca`). Loading it preserved all 115,000 packed fire cells and transport fields. The existing staffed bell and four consenting, ordinarily staffed workplaces supply the response. No QA command creates an offer, worker, source, bucket or suppression effect.

At `QA-FireBell-ReactionLoaded945`, three volunteers each carried one native Water good toward the target. The fourth employee continued ordinary work. All three shared one production intake. Total inventory/carried Water rose from 297 to 300, entirely in the three equipment inventories.

Positive water application occurred at **tick 948**. By `QA-FireBell-ReactionOutcome955`, the pine was healthy with its two-log yield, ground fuel six, upper fuel eight each, zero heat/fire and ground water two. One bucket had been used; two unused goods were deposited into the small tank (`c5ba1399-b06c-4d30-ad80-d9de3a11b605`), increasing its Water from 18 to 20. Total Water was 299. All four employees had resumed their normal workplace behaviors with no response cargo or return assignment.

A second copied fixture changed only the initial Wildfire dispatch tick from 936 to **856**, preserving the native clock and all other world fields. This deliberately tests the adverse shader phase rather than naturally occurring ignition. Application occurred at tick **869**; `QA-FireBell-AdverseOutcome875` again records a healthy two-log pine, fuel 6/8/8, quenched fire, Water 299, two returned goods and all four employees back at work.

## Reload and matched unprotected outcome

Reloading the recovered tick-955 save preserved every packed fire/transport cell, every nonempty native goods inventory, all burn-accounting records, and the complete intake identity/credit record. The intake in this run was untainted with zero residual clean/dirty credit. Continuing the reloaded survivor to **tick 976** preserved its health, two-log yield, fuel 6/8/8 and Water 299.

For the control, an identical tick-936 copy was loaded and its bell paused using the normal building control. The keeper count became zero; all initial fire fields still matched the prepared case. No positive water application occurred. Native fire consequences killed the tree at **tick 958**, before shader fuel exhaustion. By `QA-FireBell-ControlOutcome976`, it was dead with zero log yield and all three fuel cells empty; Water remained 297. The protected and unprotected endpoints therefore differ after the same starting fire input on the same shader build.

## Evidence boundary and next work

Local evidence is in `qa-evidence/fire-response-timing-2026-09-10/`: baseline/prototype/extended GPU projects and trajectories, shader sources and hashes, failing and passing test logs, deployment hashes, exclusive native-save receipts, full Player log, and `compare-live.py` / `live-comparison.json` with **28 passing bounded claims**. The complete Player log has no exception, dispatch failure, mobilization failure or nonzero visual-effect failure. The game was closed and the controller lock released.

This closes the observed two-roll timing failure and proves useful normal Folktails response in two controlled starting phases. It does not establish all-route balance or release readiness. Next, recheck ordinary Ironteeth containment on the changed combustion baseline and measure larger fires. Competing bells, busy/critical-worker fairness, source construction replacement, full/missing return storage, stored-water policy, player feedback/art, prevention/natural ignition, representative performance and clean two-faction package acceptance remain open.
