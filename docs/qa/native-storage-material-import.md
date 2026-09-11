# Native storage material import

The legacy storage provider imported the warehouse's allowed good as fuel, even when no such stock existed, and the building provider excluded its physical body. Empty storage could therefore be nonflammable while its filter supplied imaginary material.

`TimberbornStorageMaterialImport` now includes the catalogued warehouse body and each known good type physically present in its native inventory once. Quantities remain native inventory authority. Zero stock and unknown goods do not contribute material; an unknown warehouse receives no fallback wooden fuel. The native storage provider has its own file rather than extending the runtime initializer.

## Native evidence

Evidence: `qa-evidence/live-registration-2026-09-11/`. The code passed 1,919 native tests; all 45 installed files matched the deployment. Timberborn launched normally without arguments.

Fresh import fixtures copied the existing disposable colony and removed only `Singletons.WildfireRuntime`, preserving native buildings and inventories. This deliberately tests initial import, not migration of historical fire state.

- Native small warehouse `e44b9017-ebc4-486c-85bd-cc98c97cbf75`, cell `22422`, imported empty with fuel **2**, flammability **1**. All native inventories matched the source exactly.
- Existing warehouses holding 30 FertileAsh or 30 Berries also retained body fuel **2**, flammability **1**; neither nonburnable stock supplied additional fuel.
- A second comparison used the Explosives filter selected and saved through native UI. Two copied fresh-import saves contained zero versus three explicitly authored Explosives in the test warehouse. Empty storage remained **2/1**; stocked storage became **3/3**, matching the body plus the catalogued good material. The filter was identical in both loaded saves and all three authored goods survived native loading.
- A normal GUI reload preserved the stocked result's exact fire/transport row, every damage row and all native inventories. `storage-native-comparison-checks.json` records seven passing checks.

An earlier Book fixture was invalid for this Iron Teeth warehouse: the native loader removed the unsupported filter and stock. It is retained as negative fixture evidence and excluded from acceptance. No ignition or explosive consequence was exercised by this import comparison.

## Remaining boundary

This corrects initial storage input. It does not yet publish newly constructed material or later stock changes into an already running simulator. That work must preserve existing spent fuel and material ownership; reimporting a whole warehouse whenever its stock changes would not be correct.
