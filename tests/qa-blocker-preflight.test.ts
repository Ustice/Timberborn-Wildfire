import { describe, expect, test } from "bun:test";
import { evaluateBlockers, parseStatusTokens } from "../scripts/qa-blocker-preflight.ts";

describe("qa-blocker-preflight", () => {
  test("parses Timberborn status tokens", () => {
    const tokens = parseStatusTokens(
      "wildfire_command_result command=status success=true runtime_loaded=true tick_count=123 gpu_field_renderer_updated_tick=placeholder",
    );

    expect(tokens).toMatchObject({
      command: "status",
      gpu_field_renderer_updated_tick: "placeholder",
      runtime_loaded: "true",
      tick_count: "123",
    });
  });

  test("flags renderer counter blocker after active visual deltas", () => {
    const reports = evaluateBlockers(
      parseStatusTokens(
        [
          "runtime_loaded=true loaded_game_ready=true simulator_integrated=true",
          "gpu_field_renderer_enabled=true gpu_field_renderer_material_ready=true gpu_field_renderer_surface_bound=true",
          "last_delta_consumer_visual_effect_events=12",
          "gpu_field_renderer_visible_regions=0 gpu_field_renderer_updated_regions=0",
          "gpu_field_renderer_last_nonzero_updated_regions=0 gpu_field_renderer_max_updated_regions=0",
        ].join(" "),
      ),
    );

    expect(reports.find((report) => report.issue === 45)?.status).toBe("blocked");
  });

  const burnReports = (proof: string) => {
    const ready = "runtime_loaded=true loaded_game_ready=true simulator_integrated=true";
    return evaluateBlockers(parseStatusTokens(`${ready} ${proof}`)).filter(({ issue }) => issue === 43 || issue === 44);
  };

  test("blocks sustained heat that never started a burn", () => {
    const reports = burnReports(
      "burn_duration_proof_status=queued burn_duration_proof_sustained_heat_complete=true " +
        "burn_duration_proof_burn_start_tick=placeholder burn_duration_proof_depletion_tick=placeholder",
    );
    expect(reports.map(({ status }) => status)).toEqual(["blocked", "blocked"]);
  });

  test.each([
    "burn_duration_proof_status=no_depletion_timeout burn_duration_proof_timed_out=true",
    "burn_duration_proof_status=no_depletion_timeout",
    "burn_duration_proof_timed_out=true",
  ])("blocks a timeout after ignition even in a partial capture (%s)", (timeout) => {
    const reports = burnReports(
      `${timeout} burn_duration_proof_burn_start_tick=10 burn_duration_proof_depletion_tick=placeholder ` +
        "burn_duration_proof_elapsed_burn_ticks=65 burn_duration_proof_timeout_ticks=64",
    );
    expect(reports.map(({ status }) => status)).toEqual(["blocked", "blocked"]);
    for (const report of reports) expect(report.blockers.join(" ")).toContain("timed out");
  });

  test.each(["queued", "burning", "depleted"])("keeps %s trials runnable without a failure signal", (state) => {
    const reports = burnReports(`burn_duration_proof_status=${state} burn_duration_proof_timed_out=false`);
    expect(reports.map(({ status }) => status)).toEqual(["ready", "ready"]);
  });

  test("keeps stored-material and persistence blockers until fixture-specific proofs exist", () => {
    const reports = evaluateBlockers(
      parseStatusTokens(
        [
          "runtime_loaded=true loaded_game_ready=true simulator_integrated=true",
          "last_delta_consumer_stored_good_burn_destroyed_items=1",
          "last_delta_consumer_stored_good_burn_hazardous_goods=0",
          "contamination_fire_contaminated_burn_sources=0",
          "fertile_ash_collected_goods=0 fertile_ash_collection_depleted_cells=0",
          "last_delta_consumer_crop_burn_killed_crops=0 ash_water_washout_tainted_ash_washed=0",
        ].join(" "),
      ),
    );

    expect(reports.find((report) => report.issue === 60)?.blockers).toContain(
      "No explosive stored-good or native blast proof in this status.",
    );
    expect(reports.find((report) => report.issue === 17)?.blockers).toContain(
      "Fertile ash collection/depletion is not proven.",
    );
  });
});

describe("settlement fixture evidence", () => {
  const ready = "runtime_loaded=true loaded_game_ready=true simulator_integrated=true";
  const loss = "last_delta_consumer_stored_good_burn_destroyed_items=1";
  const ash = "fertile_ash_collected_goods=1 fertile_ash_collection_depleted_cells=1";
  const crop = "last_delta_consumer_crop_burn_killed_crops=1";
  const runoff = "ash_water_washout_tainted_ash_washed=1";
  const hazards = "last_delta_consumer_stored_good_burn_hazardous_goods=1 ash_field_contaminated_burn_sources=1";
  const status = (data: string) => `wildfire_command_result command=status success=true ${ready} ${data}`;
  const gate = (input: string, issue = 17) =>
    evaluateBlockers(parseStatusTokens(input)).find((report) => report.issue === issue);

  test("reads only the latest response, including a prefixed readiness line", () => {
    const transcript = [
      status(`${loss} ${ash} ${crop}`),
      `[log] wildfire_command_result command=qa-readiness success=true ${ready} ${loss} ${ash} ${runoff}`,
      `unrelated_event ${crop}`,
    ].join("\r\n");
    expect(gate(transcript)).toMatchObject({
      status: "blocked",
      blockers: ["Crop-specific burn counters are not proven."],
    });
  });

  test("keeps adjacent outbox captures separate even without a trailing newline", () => {
    const first = status(`${crop} ${loss} ${ash}`);
    const last = status(`${loss} ${ash} ${runoff}`);
    expect(gate(first + last)).toEqual(gate(last));
  });

  test("does not infer a single capture from unmarked lines", () => {
    expect(() => gate(`${ready} ${loss} ${ash}\n${crop} ${runoff}`)).toThrow();
    expect(gate(`${ready} ${loss} ${ash} ${crop} ${runoff}`)?.status).toBe("ready");
  });

  test.each(["command=status success=false", "command=help success=true", "command=status"])(
    "rejects an unusable final result even after a successful status (%s)",
    (reply) => {
      const previous = status(`${loss} ${ash} ${crop} ${runoff}`);
      expect(() => gate(`${previous}\nwildfire_command_result ${reply}`)).toThrow();
    },
  );

  test("requires actual loss and washout, with either receipt accepted for each", () => {
    const base = `${loss} ${ash}`;
    expect(gate(status(`${base} last_delta_count=12 ash_water_washout_water_taint_attempts=1`))?.blockers).toHaveLength(2);
    expect(gate(status(`${base} ${crop} ${runoff}`))).toMatchObject({ status: "ready", blockers: [] });
    const alternate = "last_delta_consumer_crop_burn_yield_lost=1 ash_water_washout_water_taint_successes=1";
    expect(gate(status(`${base} ${alternate}`))).toMatchObject({ status: "ready", blockers: [] });
  });

  test("stored-material hazards alone cannot prove inventory loss", () => {
    expect(gate(status(hazards), 60)).toMatchObject({
      status: "blocked",
      blockers: ["No current stored-good destruction proof in this status."],
    });
    expect(gate(status(`${hazards} ${loss}`), 60)).toMatchObject({ status: "ready", blockers: [] });
  });

  test("a world that is no longer loaded cannot pass either fixture gate", () => {
    const stale = status(`${loss} ${hazards} ${ash} ${crop} ${runoff}`).replace("runtime_loaded=true", "runtime_loaded=false");
    for (const issue of [17, 60]) expect(gate(stale, issue)?.status).not.toBe("ready");
  });
});
