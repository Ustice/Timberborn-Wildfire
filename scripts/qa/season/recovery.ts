import { copyFileSync, existsSync, mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { stagePlayerObserver } from "../field/player";
import { stageResponse } from "../field/response";
import { layout, launch, newTrial } from "../forest/launch";
import { checksum } from "../forest/session";
import { recoveryBuild } from "./recovery-build";

export function markFieldAudit(path: string) {
  if (Bun.env.WildfireAuditFieldDeltas?.toLowerCase() !== "true") return;
  if (Bun.env.WildfireStageTrace !== "true" || Bun.env.WildfireVerifyProjection?.toLowerCase() === "true")
    throw new Error("Filtered field audits require stage timing without projection verification");
  writeFileSync(join(path, "audit-fields"), "1");
}

// Only a freshly created temporary copy may be transformed. watchRecovery
// archives its own sealed input and verifies it again after shutdown.
export async function withPrivateFixture(script: string, mode: string, input: string, run: (file: string) => Promise<void>) {
  const temp = mkdtempSync(join(tmpdir(), "wildfire-fixture-"));
  try {
    const file = join(temp, "prepared.timber");
    const result = Bun.spawnSync(["python3", "-B", join(import.meta.dir, script), mode, input, file],
      { stdout: "inherit", stderr: "inherit" });
    if (!result.success) throw new Error("Could not prepare private fixture");
    await run(file);
  } finally {
    rmSync(temp, { recursive: true });
  }
}

export async function watchRecovery(previous: string, source: string, seal: string, marker: string,
    mode: string, finishDay: number, audit: string, prepare?: (probe: string) => void) {
  if (checksum(source) !== seal || JSON.parse(readFileSync(join(layout.mod, "manifest.json"), "utf8")).Id !== "JasonKleinberg.Wildfire")
    throw new Error("Expected the pinned colony and development installation");
  const name = newTrial();
  const path = join(layout.runs, name);
  console.log("Trial", path);
  mkdirSync(path);
  mkdirSync(join(path, "copy"));
  const copy = join(path, "copy", name + ".timber");
  copyFileSync(source, copy);
  if (checksum(copy) !== seal) throw new Error("Copy changed");
  writeFileSync(join(path, marker), mode);
  writeFileSync(join(path, "season"), String(finishDay));
  const plan = recoveryBuild(previous, marker, mode, Bun.env);
  if (plan.build === "player") stagePlayerObserver(path, "season");
  else stageResponse(path, "season");
  const traffic = Bun.env.WILDFIRE_TRAFFIC;
  const traceTraffic = traffic === "1" || traffic === "bypass";
  if (traceTraffic) {
    if (!existsSync(join(path, "player-package.json"))) throw new Error("Traffic sampling needs a player trial");
    writeFileSync(join(path, "traffic"), traffic);
  }
  prepare?.(join(path, "probe"));
  const bundle = "ComputeShaders/wildfire_compute_mac";
  const comparison = plan.allowPin ? Bun.env.WILDFIRE_GROVE_SHADER_SHA256 : undefined;
  const expected = comparison ?? checksum(join(previous, "probe", bundle));
  if (expected !== checksum(join(path, "probe", bundle)))
    throw new Error("Use the same compute bundle on restart");
  await launch(name, "Following the colony after the grove burn.");
  if (checksum(copy) !== seal || checksum(source) !== seal) throw new Error("Source or copy changed");
  const result = Bun.spawnSync(["python3", "-B", join(import.meta.dir, audit), path, source],
    { stdout: "inherit", stderr: "inherit" });
  if (!result.success) throw new Error("Recovery audit failed");
  if (traceTraffic) {
    const report = Bun.spawnSync(["python3", "-B", join(import.meta.dir, "traffic.py"), path, "--complete"],
      { stdout: "inherit", stderr: "inherit" });
    if (!report.success) throw new Error("Traffic audit failed");
  }
}
