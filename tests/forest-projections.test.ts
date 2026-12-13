import { expect, test } from "bun:test";
import { verifyProjections } from "../scripts/qa/forest/verify-projections";

const profile = "wildfire_owned_runtime_profile tick=41 layout_reused=True layout_compared=True " +
  "native_projection_reused=False native_projection_compared=False refreshed_buildings=2 refreshed_baseline=True";
const dispatch = "wildfire_timberborn_runtime_dispatched game_update_id=10 tick=41 delta_count=0";
const trial = [profile.replace("tick=41", "tick="), profile, dispatch].join("\n");

test("verified counts exclude deferred handoffs and count simultaneous changes once", () => {
  expect(verifyProjections(trial)).toEqual({ dispatches: 1, layouts: 1, observations: 0, patches: 1 });
});

test("reject a release build, partial comparisons, unverified observations and missing flags", () => {
  expect(() => verifyProjections(trial.replaceAll("layout_compared=True", "layout_compared=False"))).toThrow();
  expect(() => verifyProjections(trial.replace("layout_compared=True", "layout_compared=False"))).toThrow();
  expect(() => verifyProjections(trial.replace("projection_reused=False", "projection_reused=True"))).toThrow();
  expect(() => verifyProjections(trial.replaceAll("layout_compared=True", ""))).toThrow();
});

test("every completed dispatch must have exactly one matching profile", () => {
  expect(() => verifyProjections(dispatch)).toThrow("No owned layout profiles");
  expect(() => verifyProjections(trial.replace(dispatch, ""))).toThrow();
  expect(() => verifyProjections(trial + "\n" + trial)).toThrow();
  expect(() => verifyProjections(trial.replace(dispatch, dispatch.replace("tick=41", "tick=42")))).toThrow();
  expect(() => verifyProjections("")).toThrow();
});
