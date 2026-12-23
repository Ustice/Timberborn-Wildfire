import { diagnosticFields } from "../forest/diagnostic-fields";

// The local recorder covers 240 native ticks, three fire steps per five
// ticks. A restored colony can open at a nonzero fire tick.
const steps = 240 * 3 / 5;

function localPlan({ tick, count, flag }: ReturnType<typeof diagnosticFields>) {
  const stock = flag("building_slots_kept");
  const growth = flag("tree_growth_planned");
  if (flag("layout_compared") !== (stock || growth) || (stock && growth))
    throw new Error("Local plan and rebuild comparison disagree at " + tick);
  if (!stock && !growth) return;

  if (!flag("layout_reused") || flag("refreshed_baseline") || count("refreshed_piles") ||
      flag("stationary_reconciled") || flag("scanned_reconciled"))
    throw new Error("Unexpected layout for local plan at " + tick);
  const buildings = count("refreshed_buildings");
  const plants = count("refreshed_plants");
  const requests = count("owner_requests");
  if (stock && buildings > 0 && !plants && !requests) return "stock";
  if (growth && !buildings && plants === 1 && requests > 0) return "growth";
  throw new Error("Local plan conflicts with material changes at " + tick);
}

export function verifyFieldAudit(log: string) {
  const lines = log.split(/\r?\n/);
  const events = (name: string) => lines.filter(line => line.startsWith(name + " ")).map(diagnosticFields);
  const initialized = events("wildfire_owned_runtime_initialized");
  if (initialized.length !== 1) throw new Error("Expected one fire initialization");
  const opening = initialized[0].count("tick");

  function series(name: string, start: number) {
    const rows = events(name);
    if (rows.length !== opening + steps - start + 1 || rows.some((row, i) => row.count("tick") !== start + i))
      throw new Error("Incomplete " + name);
    return rows;
  }

  series("wildfire_field_published", opening);
  const verified = series("wildfire_field_updates_verified", opening);
  series("wildfire_timberborn_runtime_dispatched", opening + 1);
  const plans = series("wildfire_owned_runtime_profile", opening + 1);
  const checked = { stock: 0, growth: 0 };
  for (const row of plans) {
    const kind = localPlan(row);
    if (kind) checked[kind]++;
  }
  let handoffs = 0;
  for (const [i, row] of verified.entries()) {
    const current = row.count("audited_handoffs");
    if (current < handoffs || current > i) throw new Error("Inconsistent cumulative handoff count at " + row.tick);
    handoffs = current;
  }
  return { fields: verified.length, handoffs, ...checked };
}
