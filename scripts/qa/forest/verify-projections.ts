import { diagnosticFields } from "./diagnostic-fields";

// For single-settlement diagnostic runs. Keep the samples private and print
// counts only. A release build accidentally staged in place of a verification
// build must not pass just because its comparisons all say False.
export function verifyProjections(log: string) {
  let dispatches = 0;
  let layouts = 0, observations = 0, patches = 0;
  let sampled = 0, componentLists = 0, entityLists = 0;
  for (const { tick, has, count, flag } of trialProfiles(log)) {
    if (!flag("native_full_audit")) throw new Error("Incomplete native audit at tick " + tick);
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
    if (tick === "") continue; // A deferred handoff has no completed step.
    if (has("checked_component_lists") || has("checked_entity_lists")) {
      componentLists += count("checked_component_lists", "list check count");
      entityLists += count("checked_entity_lists", "list check count");
      sampled++;
    }
    dispatches++;
    if (reused) layouts++;
    if (projected) observations++;
    if (patched) patches++;
  }
  if (!layouts) throw new Error("No independently checked layout reuse in this trial");
  if (sampled && sampled !== dispatches) throw new Error("Incomplete list checks");
  const counts = { dispatches, layouts, observations, patches };
  // Old trials have no counters. Zero is valid on a runtime using exact scans.
  return sampled ? { ...counts, componentLists, entityLists } : counts;
}

function* trialProfiles(log: string) {
  // A profile and its dispatch can both go missing. Anchor the sequence to
  // the simulator's own clock, which can resume at a nonzero saved tick.
  let committed: number | undefined;
  let pending = false, disposed = false;
  for (const line of log.split(/\r?\n/)) {
    // Resident comparisons report errors without aborting the fire step.
    if (line.startsWith("Resident projection mismatch") || line.startsWith("Resident population differs"))
      throw new Error("Resident verification failed during the projection audit");
    if (line.startsWith("wildfire_owned_runtime_initialized ")) {
      if (committed !== undefined) throw new Error("Multiple owned runtimes in projection audit");
      committed = diagnosticFields(line).count("tick");
      continue;
    }
    if (line.startsWith("wildfire_timberborn_gpu_simulator_disposed ")) {
      if (disposed || pending || diagnosticFields(line).count("tick") !== committed)
        throw new Error("Projection audit does not cover shutdown");
      disposed = true;
      continue;
    }
    if (line.startsWith("wildfire_timberborn_runtime_dispatch_failed "))
      throw new Error("Runtime dispatch failed during projection audit");
    if (line.startsWith("wildfire_timberborn_runtime_dispatched ")) {
      if (committed === undefined)
        throw new Error("No owned layout profiles. Legacy WF1 saves cannot verify WF2 projections.");
      if (!pending || diagnosticFields(line).count("tick") !== committed + 1)
        throw new Error("Completed dispatch and layout profile differ");
      committed++;
      pending = false;
      continue;
    }
    if (!line.startsWith("wildfire_owned_runtime_profile ")) continue;
    if (committed === undefined || disposed || pending) throw new Error("Unexpected layout profile");
    const profile = diagnosticFields(line);
    pending = profile.tick !== "";
    if (pending && profile.count("tick") !== committed + 1)
      throw new Error("Expected layout profile at tick " + (committed + 1));
    yield profile;
  }
  if (!disposed) throw new Error("Missing simulator shutdown in projection audit");
}
