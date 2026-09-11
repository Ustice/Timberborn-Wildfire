# Complete native colony material capture

Unknown constructed bodies retain their physical kind, authored footprint, native construction-cost witness and exact inventory roles. Their explicit unknown catalog profile supplies zero body fuel and zero damage capacity. Known physical goods still contribute their own material. Initial accounting must explicitly exclude resource roles for an unknown body; original construction metadata cannot accidentally become a wood damage budget.

The owned inventory reader now accepts the native WardenStation role and retains its original component reference, availability and reservations. Its Water stock has no fuel and is never withdrawn by the stored-fuel sink. ConstructionSite rows remain explicitly excluded from ordinary stock.

Native `Succulent` is a tree with a Water cuttable yield. It retains the Tree family and an explicit unknown zero material profile. Admission requires every declared yield and physical good to have a known inert, non-hazardous definition. Disabled yields and dead native succulents may restore that zero material; a burnable yield cannot use this route. No generic wood budget is inferred.

## Verification on September 11

All **1,958 native-assembly tests** pass. Supplied-world tests cover unknown constructed bodies with original costs, known stored fuel inside an unknown body, Warden Water with paid construction stock, complete session/codec restore of spent GPU fuel, and living, disabled-yield and dead succulent observations. Ambient inert-tree delivery makes no native tree, crop or inventory call. These managed session cases use supplied native observations.

All **45 deployed artifacts** match their source build. Timberborn launched normally without arguments. `QA-Owned-AllMaterialsFixture` is an exact copy of native `QA-Owned-MaterialsCaptured` at tick four. `QA-Owned-AllMaterialsLoaded4` preserved the entire legacy Wildfire snapshot and every native inventory exactly. After two native ticks, `QA-Owned-AllMaterialsCaptured` saved at tick six with 835 legacy targets and no burning cells; every native inventory still matched.

The development-only native capture reported **165,000 cells, 953 bodies, zero exclusions and zero material failures**, including 78 passive bodies and 67 construction inventory rows excluded from ordinary storage. Evidence is in ignored `qa-evidence/owned-colony-materials-2026-09-11/`, including final tests, deployment parity, native log, fixture manifest and exact reload checks.

This completes material-definition admission for this colony. The running game still uses legacy dispatch. Owned simulator construction, native lifecycle publication and in-game owned effect delivery remain separate validation boundaries.
