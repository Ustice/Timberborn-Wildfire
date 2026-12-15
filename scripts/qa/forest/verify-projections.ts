// For single-settlement diagnostic runs. Keep the samples private and print
// counts only. A release build accidentally staged in place of a verification
// build must not pass just because its comparisons all say False.
export function verifyProjections(log: string) {
  const dispatched: string[] = [];
  const profiles: string[] = [];
  let layouts = 0, observations = 0, patches = 0;
  let sampled = 0, componentLists = 0, entityLists = 0;
  for (const line of log.split(/\r?\n/)) {
    if (line.startsWith("wildfire_timberborn_runtime_dispatched ")) {
      const tick = line.match(/\btick=(\d+)\b/)?.[1];
      if (!tick) throw new Error("Missing dispatch tick");
      dispatched.push(tick);
      continue;
    }
    if (!line.startsWith("wildfire_owned_runtime_profile ")) continue;
    const fields = new Map(line.split(" ").slice(1).map(pair => {
      const [key, value] = pair.split("=");
      return [key, value] as const;
    }));
    const tick = fields.get("tick");
    if (tick === undefined || !/^\d*$/.test(tick)) throw new Error("Missing profile tick");
    function flag(key: string) {
      const value = fields.get(key);
      if (value !== "True" && value !== "False") throw new Error("Missing diagnostic flag " + key);
      return value === "True";
    }
    const reused = flag("layout_reused");
    const projected = flag("native_projection_reused");
    if (reused !== flag("layout_compared") || projected !== flag("native_projection_compared"))
      throw new Error("Unchecked projection or layout at tick " + tick);
    const buildings = fields.get("refreshed_buildings");
    if (!buildings || !/^\d+$/.test(buildings)) throw new Error("Missing building refresh count");
    const plants = fields.get("refreshed_plants") ?? "0"; // Older recordings predate plant updates.
    if (!/^\d+$/.test(plants)) throw new Error("Invalid plant refresh count");
    const piles = fields.get("refreshed_piles") ?? "0";
    if (!/^\d+$/.test(piles)) throw new Error("Invalid pile refresh count");
    const patched = flag("refreshed_baseline") || Number(buildings) > 0 || Number(plants) > 0 || Number(piles) > 0;
    if (patched && !reused) throw new Error("Partial update during rebuild at tick " + tick);
    if (!tick) continue; // A deferred handoff has no completed step.
    if (fields.has("checked_component_lists") || fields.has("checked_entity_lists")) {
      const count = (key: string) => {
        const value = fields.get(key);
        if (!value || !/^\d+$/.test(value) || !Number.isSafeInteger(Number(value)))
          throw new Error("Invalid list check count at tick " + tick);
        return Number(value);
      };
      componentLists += count("checked_component_lists");
      entityLists += count("checked_entity_lists");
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
