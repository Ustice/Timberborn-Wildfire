# Owned harvested tree stock

Ordinary native cutting can leave goods in the tree's own `GoodStack`. A copied native Oak fixture reproduced the unsupported state: after a normal worker cut, four Logs remained in `Inventory:GoodStack`, two were carried, and the next owned step rejected the remnant. The fixture changed one already empty stump into a mature Oak before loading; the cut and logistics were ordinary native gameplay. Its exact edit is recorded in `qa-evidence/owned-native-staging-2026-09-11/oak-harvest-fixture.json`.

The staged route retains the original native Guid, body accounting, natural receipts, and all original material slots. Verified harvested stock uses material generation one at the tree's single ground cell. It allocates a distinct slot and archives the original tree material through the existing atomic handoff. Known stock slots retain their actual GPU fuel; current stock quantity never refills them. Empty collection detaches this stock slot too. A harvested tree cannot return to generation zero through ordinary observation.

Binding schema one remains byte-compatible for worlds containing only generation zero. Schema two records the generation beside each local slot. Local coordinates are unique within a generation, and every historical slot keeps its original token. Complete owned history accepts the new generation only for a Tree with its exact original GoodStack declaration and one ground slot. This is an explicit harvest transition, not a general repair or refill policy.

Delta routing uses the saved originating slot generation. Harvested-stock deltas consume the original native ground inventory and preserve fractional burn credit; they do not deliver tree damage, dry/death requests, yield loss, or charred presentation. Native withdrawals recheck removed yield, dead lifecycle, exact entity ownership, inventory topology, current enabled state, and unreserved stock. Completed burned trees cannot invent harvested stock.

Managed verification covers generation identity and paired codec roundtrip; tree-slot archives; ground-only stock; one-Log consumption; fractional credit and exact restore; no tree damage or natural receipts; no refill; empty detachment; rejected return to tree material; and missing or changing native harvest evidence. The complete suite passed 2,044 tests, followed by 16 focused tests including two additional rejection cases. Native getter tests distinguish removed wood from disabled backing wood, foreign inventory, and blocked leftover presentation.

## Native gameplay and two reloads

The replay used `QA-Owned-OakStockReplay`, copied from the pre-harvest native checkpoint. Oak `db30c040-f7e1-4462-b52e-ec3329a9cd65` at (27,10,4) retained target 836 and original capacity 96. At owned tick two, normal cutting left four Logs in its ground inventory. Slots 1–3 were archived exactly, each with fuel 15; ground slot 4 was generation one with fuel two. Complete restore into a second actual GPU backend was exact (`bb110927f98cce19474ffbc864f67ecd69dfdf88aaff8e6be63d490f7b265cc6`).

After explicitly drying and igniting the ground cell, tick 28 left fuel one and fractional Log credit one; all four native Logs remained. `QA-Owned-OakStockPartial` contained a 4,530,331-byte checkpoint (`01c2ebcc28d9895fd32a207ea7828bed9c3b43c88d3fdea2337e9ddbfe63602b`). Normal native UI reload, explicit resume, and a second native save preserved that payload and every inventory exactly. No tree fire presentation was applied.

At tick 31, after reload, the second fuel loss consumed exactly one native Log. The only inventory difference was the Oak's `Inventory:GoodStack`, four Logs to three. The native Oak panel displayed three Logs. Its original profile, damage zero, and all natural receipts were unchanged; fractional credit was spent. Tick 32 retained zero fuel despite three surviving Logs.

Ordinary hauling then cleared the ground stack. Tick 33 detached slot 4, retaining its spent archive beside the three unchanged original tree archives. By tick 34 the flag contained nine Logs and the worker carried none: the flag's two original Logs plus seven surviving Oak Logs. `QA-Owned-OakStockDelivered` contained 4,530,327 bytes (`09e1b50fc28190864a2dd4674b3f6c31976e5ee1537a194d5b306d7fff81d80b`). A second normal UI reload and explicit resume preserved that entire checkpoint and every inventory exactly.

All 45 deployed files matched. Evidence is under `qa-evidence/owned-native-staging-2026-09-11/oak-stock-*`, the `QA-Owned-OakStock*` native copies, and the direct codec inspector. Production owned dispatch, general stock epochs, and structural repair remain separate work.

## Initial or newly observed harvest stock

Starting a fresh session in `QA-Owned-InitialStockFixture`, which already held four uncollected Logs, reproduced the original exclusion failure. Native capture now admits an unowned nonempty harvest only after verifying removed native wood, dead lifecycle, exact inventory ownership, and physical stock. These dynamic facts are reread before publication and are separate from original static definition witnesses. Already empty unowned remnants remain excluded.

Initial harvested owners have zero tree-body capacity and exclude every former yield and inventory from body accounting. Their complete native footprint receives never-active generation-zero bindings; only the actual ground stock receives active generation-one material. No original tree fuel, damage, or archive is invented. The same rule handles a harvested owner first observed during a lifecycle update. Once known, normal retained accounting and GPU history remain authoritative.

All 2,048 native tests pass, including initial and newly observed stock, exact restore, zero body accounting, no invented tree archives, actual stock consumption, and later empty collection. All 45 deployed files matched.

Native fresh startup in `QA-Owned-InitialStockReplay` admitted the Oak's four Logs with zero tree-body capacity, no archives, and only its ground-stock slot active. After one step, actual GPU restore was exact. `QA-Owned-InitialStockSaved` contained a 4,530,143-byte checkpoint (`69ef7f95c6af9503d680409675a34660991b274da41d9f92f4ed36501b2238bd`). Normal native UI load of a copied save, explicit resume, and `QA-Owned-InitialStockReloaded` preserved that checkpoint and every inventory exactly, with no fire presentation applied. Evidence is under `qa-evidence/owned-native-staging-2026-09-11/initial-stock-*`.
