# Fire Bell preparation — September 10, 2026

Source `be08657` adds normal Fire Bell construction, native keeper work and saved workplace volunteer controls. Source `134352c` adds native checkbox styling. Both were installed as local development Release builds on macOS / Apple M2 Pro, Timberborn `1.1.2.4-52e959e-xsm`. Both launches used no command-line arguments.

This is a verified preparation slice. **The bell does not dispatch brigades yet**, and its description and panel say so. The existing finite-water responder remains an explicit prototype. The proposed one-keeper, workplace-opt-in policy is being developed toward the accepted community response; the three-worker limit and response coverage are not established gameplay evidence.

## Normal construction and staffing

Loaded the copied `QA-Folktails-Healthy220` settlement. The Fire Bell appeared in the ordinary Folktails Water menu, with no science unlock or developer-tool requirement. Placing it created a native construction site requiring ten logs, rather than a finished free building. Ten logs is provisional tuning.

The site is `dcff8b4f-2a39-4f7c-bf41-462e5d55ee14` at native `(16,18,4)`, with a two-by-two footprint. The controller marked trees and placed paths through normal UI controls. The existing lumberjack harvested the wood and native builders delivered the required logs. The panel showed 6/10 logs at tick 440 and 8/10 at 541; native save `QA-FireBell-Built640` records the finished building at tick 641 and its ten delivered construction goods. No command supplied logs or completed the building.

Native district diagnostics correctly reported a gap beside a lodge after completion. Adding the entrance and two connecting road tiles joined the bell to District 1. The finished access is `(16.5,4,20.5)` in Unity coordinates. Construction-site access alone did not prove the finished building was connected.

By checkpoint `QA-FireBell-Staffed840` at actual tick 841, Nuenvan (`594631f2-8dbb-4a03-9b1a-d0f265f4d662`) had been assigned through normal staffing. Native serialization records the bell as both the worker's employer and `Enterer.CurrentBuilding`, with `WaitInsideIdlyWorkplaceBehavior` and `WaitExecutor` running. The panel shows one of one keepers. No QA command assigned or moved the keeper.

## Workplace consent and reload

Existing workplaces load protected. The Lumberjack Flag (`23254f44-11de-41e3-ae60-7ebd45bb4feb`) was opted in using its new checkbox; the panel explains that volunteering permits temporary interruption to production. The bell itself cannot volunteer its keeper. The current control is restricted to Folktails workplace templates.

After a fresh normal launch of `134352c`, loading the exact staffed checkpoint and saving `QA-FireBell-Reload841` preserved the bell, keeper employment, native entered-building state, every saved workplace choice and every nonempty native inventory goods list. The lumberjack's checkbox remained checked. Unchecking it changed the explanation to protected work, and `QA-FireBell-Protected841` persisted `Volunteers=false`.

Source revocation requests cancellation of an already borrowed worker while leaving retained-water recovery independent. This run had no active borrowed trip, so it proves the control and persistence, not mid-trip cancellation through this UI.

## New material-lifecycle finding

Ordinary logging exposed stale live simulator fuel. Five harvested native pines retain fifteen fuel-8 simulator cells in the tick-841 pre-reload checkpoint, despite their native cutting state. Reload removes that stale fuel by reconciling the current world. The original incident pine at `(27,10,4)` is among those owners; its live cells 21027 and 26027 retain fuel 8 before reload and become fuel 0 afterward. No fire stimulus was applied during this preparation run.

Follow-up `2497558` [corrects harvested-tree retirement during ordinary play](tree-fuel-retirement-live.md), with three changed cells and exact subsequent reload parity. Broader native material lifecycle integration remains open.

This is distinct from the corrected [residual-heat reload defect](residual-heat-reload-live.md): native harvest changes must update material occupancy during ordinary play, without waiting for a reload. The follow-up closes this harvest defect; automatic brigade target selection remains a separate integration gate. The older active-fire and loaded-bucket fixtures remain separate, unchanged saves.

## Validation and remaining work

The full native suite passed **1,853 tests, zero failures or skips** after the preparation implementation. New cases exercise real native preview composition against an ordinary two-by-two lodge, native consent serialization, unsupported-workplace refusal and older saves without consent. The final styling revision built successfully. Forty-four deployed files, including the new blueprint, model, faction collection, localization and all DLL/PDB/bundle files, matched their source/build hashes. Both complete native logs contain no exception or dispatch failure.

Local evidence lives in `qa-evidence/firebell-preparation-2026-09-10/`: deployment and test logs, installed hashes, exclusive native-save receipts, extracted checkpoint state, keeper and inventory comparison, fifteen-cell reload difference and all five harvested native owners. Timberborn was closed and the controller lock released afterward.

Remaining work includes the harvested-material lifecycle, normal bell mobilization, bounded donor selection, natural-water discovery and stored-water policy, elevated working reach, repeated targeting, cancellation feedback, range display and the complete two-faction release acceptance. This checkpoint does not certify brigade dispatch or package readiness.
