import { diagnosticFields } from "./diagnostic-fields";

// For single-settlement diagnostic runs. Keep the samples private and print
// counts only. A release build accidentally staged in place of a verification
// build must not pass just because its comparisons all say False.
export function verifyProjections(log: string) {
  const dispatched: string[] = [];
  const profiles: string[] = [];
  let layouts = 0, observations = 0, patches = 0;
  let sampled = 0, componentLists = 0, entityLists = 0;
  for (const line of log.split(/\r?\n/)) {
    // Resident comparisons report errors without aborting the fire step.
    if (line.startsWith("Resident projection mismatch") || line.startsWith("Resident population differs"))
      throw new Error("Resident verification failed during the projection audit");
    if (line.startsWith("wildfire_timberborn_runtime_dispatched ")) {
      const { tick } = diagnosticFields(line);
      if (!tick || !/^\d+$/.test(tick)) throw new Error("Missing dispatch tick");
      dispatched.push(tick);
      continue;
    }
    if (!line.startsWith("wildfire_owned_runtime_profile ")) continue;
    const { tick, has, count, flag } = diagnosticFields(line);
    if (tick === undefined || !/^\d*$/.test(tick)) throw new Error("Missing profile tick");
    const reused = flag("layout_reused");
    const projected = flag("native_projection_reused");
    if (reused !== flag("layout_compared") || projected !== flag("native_projection_compared"))
      throw new Error("Unchecked projection or layout at tick " + tick);
    const buildings = count("refreshed_buildings", "building refresh count");
    // Older recordings predate plant and pile updates.
    const plants = has("refreshed_plants") ? count("refreshed_plants", "plant refresh count") : 0;
    const piles = has("refreshed_piles") ? count("refreshed_piles", "pile refresh count") : 0;
    const patched = flag("refreshed_baseline") || buildings > 0 || plants > 0 || piles > 0;
    if (patched && !reused) throw new Error("Partial update during rebuild at tick " + tick);
    if (!tick) continue; // A deferred handoff has no completed step.
    if (has("checked_component_lists") || has("checked_entity_lists")) {
      componentLists += count("checked_component_lists", "list check count");
      entityLists += count("checked_entity_lists", "list check count");
      sampled++;
    }
    profiles.push(tick);
    if (reused) layouts++;
    if (projected) observations++;
    if (patched) patches++;
  }
  if (dispatched.length && !profiles.length)
    throw new Error("No owned layout profiles. Legacy WF1 saves cannot verify WF2 projections.");
  if (profiles.length !== dispatched.length || profiles.some((tick, i) => tick !== dispatched[i]) ||
      new Set(profiles).size !== profiles.length)
    throw new Error("Completed dispatches and layout profiles differ");
  if (!layouts) throw new Error("No independently checked layout reuse in this trial");
  if (sampled && sampled !== profiles.length) throw new Error("Incomplete list checks");
  const counts = { dispatches: profiles.length, layouts, observations, patches };
  // Old trials have no counters. Zero is valid on a runtime using exact scans.
  return sampled ? { ...counts, componentLists, entityLists } : counts;
}
