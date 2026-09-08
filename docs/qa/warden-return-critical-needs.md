# Warden return yields to critical needs

Source `b5acb80`, regression `2f140a7`, based on `bb06821`.

A Returning Warden previously bypassed the critical-needs predicate and could keep its native executor until arrival or the two-hour timeout. Native `BehaviorManager.Tick` ticks the current executor first and only processes behaviors after it clears. Native `TickRunningExecutor` retains a Running result. Higher-priority critical roots therefore did not preempt this return.

The two-line correction routes Returning + `NeedManager.AnyNeedIsInCriticalState()` through the existing `Finish`: release any owned stock reservation, stop the owned walk, finish the sortie and release its pause. It publishes `Interrupted` / `Critical needs; water retained`. Native equipment stock is neither returned, consumed nor refunded. Other phases keep their existing retreat behavior. The indeterminate-delivery hold and unavailable-observation handling still run first.

## Evidence

- Before the fix, actual installed manager/NeedManager tests failed in both critical cases: `_runningExecutor` remained the Warden in Returning. Two noncritical cases and the poison control passed. `/tmp/wildfire-warden-return-needs/red.log`: **2 failed, 3 passed**.
- Fixed focused Warden needs/sortie/behavior and shared walk tests: **30 passed**. `.../green.log`.
- Full Release native suite at `b5acb80`: **1,813 passed, 0 failed/skipped**. `.../full-native.log`.
- Every new case retains native `Inventory.AmountInStock("Water") == 1`. Critical success records owned stop/release and native manager clearing; noncritical Running preserves ownership. Explicit lifecycle poison retains ownership, pauses movement and continues rejecting saves.
- Actual native IL is retained at `/tmp/wildfire-warden-return-needs/manager-tick.il.txt` and `critical-root.il.txt`. `CriticalNeederRootBehavior.Decide` uses the native critical-need behavior picker and transfers to the selected need behavior.

The fixture supplies the native need set, current executor and native GoodRegistry-backed equipment inventory, and uses actual Character construction, Mortal/NeedManager getters, manager ticking and inventory stock reads. Existing concrete FireWalk protocol driver replaces Unity-only navigation. Normal runtime field readers receive supplied safe/unsafe cells; these are not an actual outdoor actor-position or live fire proof. The test pre-seeds the expected status text to avoid unsupported Unity `Debug.Log` ECall execution; production logging is unchanged. No engine, game, deployment, refill, physical return or full save/reload proof was run here.

## Deliberate safety boundary

Urgent need now releases Warden ownership even when the supplied field is unsafe. That restores normal native critical arbitration; it **does not guarantee its next route is fire-safe**. `FireSafetyField` monitors the owned Warden path, while native critical-needs selection has no Wildfire field integration. The native GoodCarrier emergency prototype's separate holding policy does not establish a policy for Warden private Water. No new emergency root, flee priority or generic interruption mechanism is introduced.

The separate first-release gap remains: validate safe civilian/urgent movement after response ownership is released. Existing Warden logical access/arrival semantics and physical application proof gates are unchanged by this correction.
