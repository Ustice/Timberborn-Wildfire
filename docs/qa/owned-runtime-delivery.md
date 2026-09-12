# Owned consequences at the normal resource boundary

The owned consumer now has a runtime delivery entry that requires the same native resource coordinator and an existing whole-dispatch save exclusion. The simulator step runs before the consumer acquires the native mutation latch. Water and ash executors can therefore use their existing resource commit boundaries; the owned consumer subsequently resolves and applies the returned burn consequences under that same coordinator.

The standalone prototype entry remains unchanged. Neither entry permits reentrant consumer operations. Only an explicit `NotApplied` exception from the step remains retryable. A committed or uncertain step without complete owned consequences invalidates the session; any failure during consequence preflight or mutation also prevents saving. A consequence callback cannot evade invalidation by throwing an exception labeled `NotApplied` after it mutates native state.

Release-policy native managed validation on September 12, 2026 passed all 2,107 tests. Five coordinator contract cases exercise one committed water application followed by one body-damage delivery, save and reentry rejection in both callbacks, deferred and unapplied retry, failure after payment, consequence mutation failure, and rejection of a foreign coordinator or absent dispatch scope. Evidence is in `qa-evidence/owned-native-staging-2026-09-11/owned-runtime-delivery-{focused,all}.log`.

This is an integration seam, not production activation or live gameplay proof. The initializer still uses legacy dispatch. Owned native lifecycle preparation, coherent publication and persistence, resource-aware material handoff, and bounded planning cost remain required before enabling the owned runtime.
