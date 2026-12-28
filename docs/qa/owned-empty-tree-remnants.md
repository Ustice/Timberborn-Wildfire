# Empty harvested tree remnants

An ordinary cut can leave Logs in the tree’s own `GoodStack`. Disabled harvesting or a visible stump alone cannot tell Wildfire whether any wood remains. Check both the removed yield and the inventory before changing fuel ownership.

| Native observation | World synchronization |
| --- | --- |
| Verified empty stump with no prior owner | Exclude as `EmptyTreeRemnant`. Create no fuel, binding or history. |
| Verified empty stump with an existing owner | Detach active material and archive its exact slots. Keep the owner, accounting, damage and receipts until native removal. |
| Harvested tree with physical goods | Check the [harvested ground stock](owned-harvest-stock.md) separately before treating the goods as fuel. |
| Incomplete or changed evidence | Refuse the empty-stump transition. Never infer consumption or restore fuel. |

## What must be current

Full discovery checks the tree and cuttable components, unique named wood yield, removal policy, dead lifecycle and ownership of both stack and inventory. A cut needs `CanShowLeftoverModel` and `IsYieldRemoved`. Emptiness requires both an empty live inventory and no captured stock.

During a repeated walk, `PlantBindings.Matches` first checks the ordered component references, current yields, role assignments, inventory identities, owners and contents. Only then can it use those bindings to check the cut, decorator links and death without scanning the components again. The component list fixes the presence of a death-time yield remover. It says nothing about mutable lifecycle flags.

`MatchesExclusion` rechecks identity, placement, the body and the live empty stack before reusing an exclusion. A delivery or ownership change invalidates that reading. Derive detachment permission again on each walk. Never persist it in a save or use it to authorize a fresh activation.

## Regression checks

- `NativeRetainedTreeMaterialEvidenceTests` changes the cut, decorator, tree owner and death flag in place. It also exercises stack replacement, delivery and removal policy.
- `OwnedWorldAdvancementTests` rejects a missing empty observation and a change during preflight. `OwnedTreeHarvestAdvancementTests` covers stock, collection and retained history.
- On a copied settlement, let a lumberjack cut a Pine and deliver the Logs. Check the archived slots, unchanged fire damage and receipts, then reload. Open a fresh simulation on the same delivered world and verify the stump contributes no owner. The original native fixtures used `QA-Owned-HarvestProgress3`, `QA-Owned-HarvestDelivered` and `QA-Owned-InitialEmptyRemnant`.
