# Native harvest trial

Build GroveSalvage.csproj by itself. This is a separate research mod for a copy of the short-hold aftermath (tile 101, weather offset 240, mortality and scar export). Use the same disposable save name and FIELD_DIR setup as the field trial. Never install both probes together.

The probe reloads the damaged cohort by identity, marks only exhausted original pines for cutting, and observes the existing lumberjack flag until stock increases or 1,200 ticks pass. It exports harvest.timber to the trial folder. Repeat on a disposable copy of that export with a fresh output folder. Run check_salvage.py with the original aftermath, first folder and second folder.

In the first trial, 18 mature dead pines offered two logs each. The 18 immature dead pines offered none. The crew cut tile 101 on tick 311 and delivered two logs by tick 331. After a fresh load the same tree had zero yield. The crew cut tile 102 at tick 59 and the flag held four logs by tick 80. Both original identities remained in the second save as dead pines with zero log yield. The fire records and cutting area survived both exports.

This is native recovery with no fire penalty to log yield. Combustible fuel was exhausted on both trees. The flag received actual goods through game work, with no edits to the workers or inventory.

## Alternative outcome for an exhausted mature pine

Add the fallen-log marker in a fresh folder for each of two launches. Use the short-hold aftermath and then a copy of the first harvest.timber. Pass the original aftermath and both trial folders to check_fall.py. The fixture stays paused. No cutting area is designated.

A trial that called DecreaseYield expecting to leave one log on the tree failed. Timberborn treats a decrease as a cut. The remaining log becomes a GoodStack inventory on the same entity. The separate fallen-log trial verifies that behavior on the mature, exhausted ignition pine at tile 101. A fresh process restored zero cuttable logs and one stacked log with no second cut. This is an alternative to the standing salvage trial. It proves neither hauling nor how loose fuel should burn.

## Keeping the log on the tree

The [standing timber check](../native/README.md) uses the installed cut, reservation and carrying code across three Unity processes. Only a real harvest should create cargo. This is a separate prototype from the two in-game experiments above.
