import { expect, test } from "bun:test";
import { verifyProjections } from "../scripts/qa/forest/verify-projections";

const start = "wildfire_owned_runtime_initialized origin=saved_world tick=40 width=128";
const stop = "wildfire_timberborn_gpu_simulator_disposed tick=41 queued_changes=0 listener_count=0";
const profile = "wildfire_owned_runtime_profile tick=41 native_full_audit=True layout_reused=True layout_compared=True " +
  "native_projection_reused=False native_projection_compared=False refreshed_buildings=2 refreshed_baseline=True";
const dispatch = "wildfire_timberborn_runtime_dispatched game_update_id=10 tick=41 delta_count=0";
const deferred = profile.replace("tick=41", "tick=");
const trial = [start, deferred, profile, dispatch, stop].join("\n");

function step(tick: number) {
  return [profile, dispatch].join("\n").replaceAll("tick=41", "tick=" + tick);
}

test("verify the entire fire clock from load to shutdown, including both endpoints", () => {
  const finish = stop.replace("tick=41", "tick=43");
  const steps = [step(41), step(42), step(43)];
  const audit = (...rows: string[]) => verifyProjections([start, ...rows, finish].join("\n"));
  expect(audit(...steps).dispatches).toBe(3);
  for (let i = 0; i < steps.length; i++)
    expect(() => audit(...steps.filter((_, j) => i !== j))).toThrow();
  expect(() => audit(step(42), step(41), step(43))).toThrow();
  expect(() => audit(step(41), step(41), step(43))).toThrow();
  expect(() => audit(start, ...steps)).toThrow();
  expect(() => audit(...steps, finish)).toThrow();
  for (const marker of [start, stop]) expect(() => verifyProjections(trial.replace(marker, ""))).toThrow();
});

test("each comparison needs a full native audit, including deferred reads", () => {
  for (const row of [profile, deferred])
    for (const replacement of [" native_full_audit=False", " native_full_audit=1", ""]) {
      const altered = row.replace(" native_full_audit=True", replacement);
      expect(() => verifyProjections(trial.replace(row, altered))).toThrow();
    }
});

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
  expect(() => verifyProjections(trial.replace(dispatch, dispatch + "\n" + dispatch))).toThrow();
  expect(() => verifyProjections(trial.replace(dispatch, dispatch.replace("tick=41", "tick=42")))).toThrow();
  expect(() => verifyProjections("")).toThrow();
});

test("a fresh simulation starts at zero and only completed dispatches advance the clock", () => {
  const fresh = "wildfire_owned_runtime_initialized origin=new_world tick=0";
  const end = stop.replace("tick=41", "tick=1");
  const rows = [fresh, deferred, step(1), deferred, end];
  expect(verifyProjections(rows.join("\n")).dispatches).toBe(1);
  expect(() => verifyProjections([...rows, deferred].join("\n"))).toThrow();
  expect(() => verifyProjections([fresh, step(0), end].join("\n"))).toThrow();
  expect(() => verifyProjections([start, dispatch, profile, stop].join("\n"))).toThrow();
  const failure = "wildfire_timberborn_runtime_dispatch_failed game_update_id=15";
  expect(() => verifyProjections([fresh, failure, step(1), end].join("\n"))).toThrow("dispatch failed");
});

test("duplicate readings cannot conceal a changed dispatch or an unchecked projection", () => {
  expect(() => verifyProjections(trial.replace(dispatch, dispatch + " tick=42"))).toThrow("duplicate");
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
  const input = [start, deferred + counts, profile + counts, dispatch, stop].join("\n");
  expect(verifyProjections(input)).toMatchObject({ componentLists: 15, entityLists: 3 });
  const second = step(42) + "\n" + stop.replace("tick=41", "tick=42");
  expect(() => verifyProjections(input.replace(stop, second))).toThrow("Incomplete list checks");
  for (const bad of ["", "-1", "12.5", "9007199254740992"])
    expect(() => verifyProjections(input.replaceAll("entity_lists=3", "entity_lists=" + bad))).toThrow("Invalid list");
  expect(verifyProjections(input.replaceAll("lists=15", "lists=0"))).toMatchObject({ componentLists: 0 });
});

test("layout reuse cannot mask failed independent resident checks", () => {
  // A mismatch can fall back to surface reads and still complete dispatch.
  for (const failure of ["Resident projection mismatch a vs b",
                         "Resident population differs from the living native registry."]) {
    expect(() => verifyProjections([start, profile, failure, dispatch, stop].join("\r\n"))).toThrow("Resident");
  }
  expect(verifyProjections("wildfire_population_verified residents=100\n" + trial).dispatches).toBe(1);
});
