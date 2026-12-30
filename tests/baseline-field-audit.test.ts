import { expect, test } from "bun:test";
import { verifyFieldAudit } from "../scripts/qa/baseline/field-audit";

function trace(opening = 0) {
  const log = [];
  for (let i = 0; i <= 144; i++) {
    const tick = opening + i;
    log.push(`wildfire_field_published tick=${tick} full_reads=0`);
    log.push(`wildfire_field_updates_verified tick=${tick} audited_handoffs=${i >= 3 ? 1 : 0}`);
    if (!i) {
      log.push(`wildfire_owned_runtime_initialized origin=saved_world tick=${tick}`);
      continue;
    }
    const stock = i === 1;
    const growth = i === 2;
    // Step 3 shows a mixed change that fell back to full reconciliation.
    log.push(`wildfire_owned_runtime_profile tick=${tick} layout_reused=True refreshed_baseline=False` +
      ` refreshed_buildings=${Number(stock || i === 3)} refreshed_plants=${Number(growth || i === 3)} refreshed_piles=0` +
      ` stationary_reconciled=False scanned_reconciled=False owner_requests=${Number(growth || i === 3)}` +
      ` tree_growth_planned=${growth ? "True" : "False"} building_slots_kept=${stock ? "True" : "False"}` +
      ` layout_compared=${stock || growth ? "True" : "False"}`);
    log.push(`wildfire_timberborn_runtime_dispatched game_update_id=${Math.ceil(i * 5 / 3)} tick=${tick}`);
  }
  return log.join("\n");
}

test("the opening field and both local plans are counted separately after a reload", () => {
  expect(verifyFieldAudit(trace(900))).toEqual({ fields: 145, handoffs: 1, stock: 1, growth: 1 });
  expect(verifyFieldAudit(trace().replaceAll("audited_handoffs=1", "audited_handoffs=0")).handoffs).toBe(0);
});

test("each growing tree requests at least one layer even alongside a restock", () => {
  const mixed = trace().replace("refreshed_buildings=0", "refreshed_buildings=1");
  expect(verifyFieldAudit(mixed).growth).toBe(1);
  const forest = mixed.replace("refreshed_plants=1", "refreshed_plants=2");
  expect(() => verifyFieldAudit(forest)).toThrow();
  expect(verifyFieldAudit(forest.replace("owner_requests=1", "owner_requests=3")).growth).toBe(1);
});

test("matching publications and GPU checks can both miss the same step", () => {
  const log = trace();
  for (const broken of [
    log.replace(/^wildfire_field_.* tick=7 .*\n/gm, ""),
    log.replaceAll("tick=8 ", "tick=7 "),
    log.replace("initialized origin=saved_world tick=0", "initialized origin=saved_world tick=1"),
    log.replace("profile tick=143 ", "profile tick=142 "),
    log.replace(/.*dispatched .* tick=144$/, ""),
    log.replace("tick=5 audited_handoffs=1", "tick=5 audited_handoffs=0"),
    log.replace("tick=0 audited_handoffs=0", "tick=0 audited_handoffs=1"),
  ]) expect(() => verifyFieldAudit(broken)).toThrow();
});

test("a local plan must match both the observed changes and an independent rebuild", () => {
  const log = trace();
  for (const broken of [
    log.replace("layout_compared=True", "layout_compared=False"),
    log.replace("building_slots_kept=True", "building_slots_kept=True building_slots_kept=False"),
    log.replace("tree_growth_planned=False", "tree_growth_planned=True"),
    log.replace("refreshed_plants=0", "refreshed_plants=1"),
    log.replace("refreshed_plants=1", "refreshed_plants=0"),
    log.replace("refreshed_plants=1", "refreshed_plants=2"),
    log.replace("refreshed_baseline=False", "refreshed_baseline=True"),
    log.replace("refreshed_piles=0", "refreshed_piles=1"),
    log.replace("owner_requests=1", "owner_requests=0"),
    log.replace("owner_requests=0", "owner_requests=1"),
    log.replace("layout_reused=True", "layout_reused=False"),
  ]) expect(() => verifyFieldAudit(broken)).toThrow();
});
