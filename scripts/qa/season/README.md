# Settlement watch

This private Mac observer watches a copy of a pre-Wildfire Diorama settlement cross a drought and the first temperate day. The game chooses the weather, ignition opportunities, jobs and resources. The observer sets normal 3× speed, records quarterly views, and pauses to save at day boundaries. It never changes the simulation tick or the settlement.

With Steam running and the game and Unity closed, use the guarded launcher. Confirm the usual Mods dialog when it appears.

```sh
bun scripts/qa/season/play.ts diorama
bun scripts/qa/season/play.ts resume QA-Wildfire-<completed-trial-id>
```

The first run requires the pinned private input in ExperimentalSaves and the Mac development mod. The second verifies the first run and loads its exact drought-start checkpoint into a new disposable settlement. It finishes at the next day boundary. Both return the staged install and save copy to their original locations before auditing. Never publish the trial directory.

The audit checks the game calendar, fractional fire time, every completed dispatch, a real drought roll, inventory movement, water coverage and the saved fields. Restore checks distinguish the immediate loaded field from subsequent differences in cold material. The fixture expects no fire. A changed roll or an actual incident needs investigation before changing the baseline. The historical zero-seed control is accepted only as a replay source or with the explicit offline `--allow-legacy` flag.

The game may tick during shutdown. The audit stops at the observer's final save, before the quit autosave. These measurements cover one small map. They do not establish seasonal incident rates or large-map performance.
