# Wildfire settings

These controls describe the current development build; the published Workshop build may differ.

Load your settlement, open **Settings**, and find **Wildfire** at the top.

- **Enable Wildfire** pauses or resumes fire simulation. Turning it off keeps existing fire and damage; turning it back on resumes the retained fire. Construction's fire warning is released while disabled and returns if the site is still dangerous when enabled. The rest of Timberborn continues normally.
- **Visual intensity** adjusts the presentation from 25% to 150%. The default is 100%; this control does not change fire simulation rules.

These preferences are saved in Timberborn's settings and apply across settlements. Turning Wildfire off does not repair buildings or remove saved fire. Folktails volunteers cancel their fire approach and return unused water to suitable storage; if no storage can accept it, they retain the bucket for a later retry. The [native recovery checks](qa/borrowed-return-replacement.md) cover three active volunteers, full storage and a demolished destination. Wardens withdraw to their station and return the unused charge if it has room. Otherwise they retain it for their next response, including across reload.

The [native recovery check](https://github.com/Ustice/Timberborn-Wildfire/blob/0aa83594169746975fa3d6d858bdb9e1adab1236/docs/qa/player-settings-recovery-live.md) records the verified behavior and its limits.
