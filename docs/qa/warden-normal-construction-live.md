# Native Warden station construction

On 2026-09-11, Timberborn Experimental 1.1.2 (macOS/Metal) loaded `2f68228` with the normal-construction blueprint and player-label changes. The station is available in the ordinary Water menu, costs 20 logs and 10 planks, requires no science unlock, and is placed unfinished. The native panel shows the new name and describes clean water, safe paths, and potential 20-tile coverage.

## Player actions and supplied setup

The new station `f585bc11-a647-4a33-a570-b8abf8279dcb` at `(17,21,4)` was placed through the normal game menu. Its initial native save had zero construction progress, no water, and no assigned worker. The disposable settlement copy supplied exactly 20 logs and 10 planks in its existing District Center inventory. Two path tiles were placed through the native UI; after a computer-use mouse-routing failure, six additional tiles were authored in a copied save to connect the entrance. This proves ordinary station placement and native construction/material delivery on a supplied connected route; it does not claim all eight path tiles were placed through UI.

Native builders hauled the goods and completed the station. Intermediate captures show 4 logs delivered and then 8 logs plus 8 planks. The completed station retains exactly 20 logs and 10 planks in the native construction ledger, while the District Center has none remaining. The game assigned Khemruy (`e11a2866-29f3-40f5-96e5-e0df32ff3097`) and supplied 20 water. No script filled the station or assigned that worker. The older station retained its original 20 water.

## Persistence and scope

`QA-Warden-Built430` was captured at actual fire tick **457** (the name reflects an earlier advance target; native accelerated stepping overshot). A normal Load Game reload and `QA-Warden-BuiltReload457` capture preserve the entire station component data, every native inventory, the new worker assignment, and the complete Wildfire runtime snapshot exactly. All **15 checks pass** in `qa-evidence/warden-construction-2026-09-11/construction-checks.json`.

The installed 45-file artifact comparison is `player-labels-parity.json`; `native-built457.png` records the native finished station panel. Supply and path-copy provenance are retained beside the captures. The full native suite passed **1,910 tests** on the underlying code checkpoint; these subsequent changes are blueprint/localization only. New-station fire response is a separate follow-up, and this is not the clean release-package acceptance run.
