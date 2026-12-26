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

test("duplicate readings cannot conceal a changed dispatch or an unchecked projection", () => {
  expect(() => verifyProjections(trial + " tick=42")).toThrow("duplicate");
  expect(() => verifyProjections(trial.replace("layout_compared=True", "layout_compared=False layout_compared=True")))
    .toThrow("duplicate");
});

test("plant and pile refreshes need the same independent comparison as a building", () => {
  for (const kind of ["plant", "pile"]) {
    const change = trial.replaceAll("refreshed_buildings=2 refreshed_baseline=True",
      `refreshed_buildings=0 refreshed_baseline=False refreshed_${kind}s=3`);
    expect(verifyProjections(change).patches).toBe(1);
    expect(() => verifyProjections(change.replace("s=3", "s=-1"))).toThrow(kind + " refresh");
    expect(() => verifyProjections(change.replace("layout_reused=True layout_compared=True",
      "layout_reused=False layout_compared=False"))).toThrow("Partial update");
  }
});

test("only completed steps count independently verified native list hits", () => {
  const counts = " checked_component_lists=15 checked_entity_lists=3";
  const input = [profile.replace("tick=41", "tick=") + counts, profile + counts, dispatch].join("\n");
  expect(verifyProjections(input)).toMatchObject({ componentLists: 15, entityLists: 3 });
  const second = [profile, dispatch].join("\n").replaceAll("tick=41", "tick=42");
  expect(() => verifyProjections(input + "\n" + second)).toThrow("Incomplete list checks");
  for (const bad of ["", "-1", "12.5", "9007199254740992"])
    expect(() => verifyProjections(input.replaceAll("entity_lists=3", "entity_lists=" + bad))).toThrow("Invalid list");
  expect(verifyProjections(input.replaceAll("lists=15", "lists=0"))).toMatchObject({ componentLists: 0 });
});

test("layout reuse cannot mask failed independent resident checks", () => {
  // A mismatch can fall back to surface reads and still complete dispatch.
  for (const failure of ["Resident projection mismatch a vs b",
                         "Resident population differs from the living native registry."]) {
    expect(() => verifyProjections([profile, failure, dispatch].join("\r\n"))).toThrow("Resident");
  }
  expect(verifyProjections("wildfire_population_verified residents=100\n" + trial).dispatches).toBe(1);
});
