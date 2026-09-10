# Natural ignition — September 10, 2026

Source **`785b942`** implements bounded native source observation, a deterministic Core ignition policy and a conditional GPU ignition request. In a copied Folktails colony, an eligible dry dead birch started burning through that path and displayed a native cause notification. The development test preset accelerated opportunities; this does **not** establish release pacing, native irrigation prevention or workshop ignition acceptance.

## Implementation

Native entity lifecycle registration tracks potential dead vegetation and the initial fuel-workshop allowlist: Folktails Grill/Bakery and both factions' Smelter. Identity comes from `TemplateSpec.TemplateName`, not a clone's display name. Workshops must be finished, enabled, fueled, ready to produce and staffed during working hours. Dead vegetation must be positioned and finished. At most 64 registered owners are observed per opportunity, rotating through stable entity order; there is no per-tick world scan.

Core owns eligibility and deterministic selection. Inactive, wet or irrigated, spent, hot and already burning candidates are excluded. One settlement-wide roll permits at most one source, so candidate count does not multiply the opportunity rate. The initial default is one opportunity per 480 fire ticks with chance 1/64, multiplied by four during drought. The explicit `natural-ignition-test` preset uses eight ticks and 64/64. Seed and persisted fire tick determine subsequent decisions without another saved random stream. These are initial parameters requiring live balance work.

The first draft (`94a3814`) added heat before diffusion. Live verification showed that heat dissipated without starting the selected dead birch. The correction adds an exclusive `Ignite` change, rechecks dry fuel in the shader and applies sustaining heat after diffusion. Later water or replacement commands cancel the request. Its temporary marker never enters persisted packed cells or deltas. Pending request persistence uses an explicit owned-envelope feature bit; unchanged queues keep their existing encoding. Cause feedback is emitted only after a committed transition to burning.

## Validation

- **239 Core tests** passed in the corrected solution run.
- **1,884 native managed tests** passed in the final native suite, zero failures/skips. New cases cover native template registration and pending ignition persistence.
- **All 50 actual licensed Unity shader tests** passed, zero failures/skips. The new GPU case exercises dry fuel, wet/spent rejection and cancellation by later water/replacement input.
- Build, deployment and TypeScript checks passed. All **45 installed files** matched the corrected source/build hashes.

## Native observation

Timberborn `1.1.2.4-52e959e-xsm` ran normally without command-line arguments, on macOS / Apple M2 Pro, using DevelopmentQA Release and a copied 13-beaver, 100×50×23 colony. The original `QA-FireBell-ReactionOutcome955` was copied byte-for-byte to `QA-Natural-Corrected955`.

Verified fixture SHA-256: `d0668ca89d47e25945ff3008bb25fb223d88d19d40c6269258065e9f815fdbe6`.

At tick 960 the default opportunity registered 741 owners and sampled 64: 33 eligible dead vegetation observations, 29 inactive and two without material. Roll 62 against 1/64 declined a start. No fire existed in the saved starting field.

After selecting the test preset, tick 968 sampled 64 owners: 41 dead vegetation observations, 22 inactive and one without material. The selected cell **81001**, coordinate **(1,10,16)**, belongs to dead Birch entity `782a359a-4729-4c27-ad3e-2ee4fc57374b`. It started with packed value `0x1102` (fuel 2, heat 0, no water/fire). The failed first draft left it at `0x1112`, heat 1 without fire. The corrected native save records **`0x7142`**, fuel 2, heat 4 and burning level 3. It is the only burning cell. The committed result log reports `started=true`.

The recording shows the native message: “Wildfire: dry dead vegetation caught fire. Clear dead growth or keep it irrigated.” The camera remains near the colony; the distant birch's flames are not visible in that recording. The GPU transition and native checkpoint prove the fire, while the video proves cause feedback.

The default preset was restored at tick 968. Exclusive native checkpoint **`QA-Natural-Corrected968`** has SHA-256 `47636f205ffaaf15975ebd38cddcea2f0224c9054fbca1444b239518e1d8b53a`. Water remained 299. The previously rescued pine remained alive with two-log yield and no heat/fire. The corrected Player log contains no exception or dispatch/mobilization failure.

## Evidence and remaining gates

Local evidence is under `qa-evidence/natural-ignition-2026-09-10/`: source/build hashes, test/deploy logs, fixture provenance, exclusive save receipts, `natural-source-evidence.json`, `Player-785b942.log`, `corrected-natural-start.mov` and `cause-frame.png`. `first-natural-start.mov` records the failed first draft and is diagnostic evidence only.

The original live samples contained no wet candidates or active workshops. The [reload and native irrigation follow-up](natural-ignition-prevention-live.md) now verifies exact burning-state reload, burnout/cooling and three controlled soil-moisture placements. The [workshop follow-up](natural-workshop-ignition-live.md) verifies native Grill cause/activation and pause controls. Live drought behavior, default long-run pacing, prepared/unprepared natural incidents and notification focus navigation remain open, along with broader performance and clean-package acceptance.

At the original handoff the task goal reported **blocked**, and the session was closed safely. Subsequent task-history inspection traced that status to a model-capacity error; the user explicitly resumed work. This report records completed evidence, not full-goal completion.
