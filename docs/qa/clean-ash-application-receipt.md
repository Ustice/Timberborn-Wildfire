# Conditional clean ash application prerequisite

This test covered the transaction before workers could use it. For the complete
trip, see [fertilizer delivery and recovery](https://github.com/Ustice/Timberborn-Wildfire/blob/0aa83594169746975fa3d6d858bdb9e1adab1236/docs/qa/fertilizer-native-application-live.md).

## Contract

`TryApplyCleanAsh` offers exactly one unit with an explicit limit of 1..3. A full ordinary
upload batch returns null without stepping or retaining the offered command. Otherwise the
GPU evaluates the application after earlier queued inputs and before ordinary simulation.
The paired result carries the step plus its application receipt, including valid rejection.
Only an exact `Applied / Added=1` receipt invokes the host callback. Rejection order is:
invalid ash landing surface, ash contamination, then quantity at/above the supplied limit.
The landing predicate is the simulator's existing predicate; class Terrain open soil is
valid even when the packed solid-terrain bit is zero. Actual ash remains capped at 3.

At the application stage, a rejected command leaves all fields unchanged. Acceptance changes
only ash quantity; it does not clear ash taint, soil, smoke, steam, wetness, or source flags.
Subsequent simulation can independently move, contaminate, absorb, or decay ash. Neither the
final field nor a `CellDelta` is an application receipt.

The exclusive 16-byte command uses SetMask bit12. AddFields bits25–26 are the explicit limit,
27–28 actual added quantity, 29 GPU validity, and 30–31 outcome (Applied0, Full1, Tainted2,
InvalidSurface3). Uploads contain only the limit; any uploaded receipt bit invalidates the
request. Collection retains its existing exclusive bit11 and unchanged decoding. Both use
its existing command readback backend: Unity's abstraction reads **one structured element**
and obtains four words; native `ComputeBuffer.GetData` reads one 16-byte element. No new
buffer or ninth UAV is introduced.

Generic RegisterChange and unconditional step input reject application commands. Complete
snapshot validation also rejects them from pending ordinary inputs. OWNED codecs still
serialize only validated ordinary fields: no pending application, new payload field, or
receipt may be silently persisted or replayed as an ordinary command.

Missing validity, altered identity/limit/command fields, and inconsistent outcome/quantity
are indeterminate after dispatch. Readback or native callback failure likewise fail-stop;
no zero receipt, refund, or retry is invented. A listener failure after successful callback
is `Committed`: the paired return value may be unavailable, but that application must not
be replayed. A valid rejection can also end in `Committed` listener failure with no stock
consumption. No-capacity rejection and pre-dispatch failure remain distinct.

## Native ownership

`NativeResourceCoordinator`'s internal entry uses only the attached world simulator. It
forwards to the existing transaction used for all resource operations and save exclusion.
`RequireAshApplicationCommit()` succeeds only while the validated positive receipt callback
is executing, and its privilege is cleared in finally. Read capture, transfer, water/ash
collection, and the rest of the GPU step cannot authorize fertilizer consumption. Existing
indeterminate state/reset-on-actual-world-load semantics are unchanged. Worker scheduling,
field revision advancement, consequence dispatch and satchel integration remain adoption
work; this entry is not a parallel production tick loop.

## Verification

Protocol negative draft: 12 failed / 5 passed against deliberately unconditional fabricated
success; strict decoder: 17 passed. Focused application/step/snapshot suite: 36 passed.
Original portable suite: 227 passed. Original native suite: 1,314 passed. After integration with current lifecycle and walking fixes, portable 227 and native 1,386 pass with zero failures or skips. Four added integration cases ensure lifecycle invalidation cannot hide behind an accepted callback, rejected receipt or null admission.
Managed tests exercise phase rejection, exact accepted callback, native coordinator
forwarding through its installed-assembly context, failed callback poison, and listener
failure completion. They do not execute native stock changes or GPU code. A Unity adapter test verifies the
appended structured command index and outcome bits30–31 through the existing four-word
readback abstraction. Both positive and rejected receipts retain committed failure semantics
when a later listener throws.

All seven `AshApplicationShaderTests` pass in actual Unity 6000.3.6f1 on Metal/Apple M2 Pro. They cover competing requests, earlier removal/taint, later removal, OpenSoil, rejection field preservation against an identical control simulation, falling ash after application, and malformed/stale command words. The nine related collection/external-input cases and full 46-test shader suite also pass with zero failures/skips; 101 captures contain no shader/UAV-limit warnings.

The first source shape lost its application writes before Metal translation. The corrected source joins the application and generic paths at the normal loop end, preserving their rules. The exact passing plain shader is SHA256 `97a49b3feaa9592803bb372108f70e21c2494c66c1a0e43089d3ee521fd6f5a7`; diagnostic pragmas are absent. [Failure localization and final GPU evidence](ash-application-first-gpu-failure.md) record the immutable candidates and acceptance limits. The successful branch shape does not identify a proprietary compiler pass. Native fertilizer worker, physical consumption and complete runtime adoption remain unproved by these shader fixtures.
