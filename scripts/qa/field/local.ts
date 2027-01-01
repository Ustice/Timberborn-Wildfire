import { copyFileSync, mkdirSync, readFileSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { playtestSeries } from "../../release-manifest";
import { checksum } from "../forest/session";

export function requirePackagedShaders(env = Bun.env) {
  if (env.WILDFIRE_QA_BUNDLES || env.WILDFIRE_QA_COMPUTE || env.WILDFIRE_QA_EFFECTS)
    throw new Error("Use the packaged bundles or unset WILDFIRE_QA_PACKAGE for a custom bundle trial");
}

// Give local code its own identity even when a numbered playtest occupies the mod slot.
export function stageLocalAssets(installed: string, probe: string, checkout: string, env = Bun.env) {
  const manifest = JSON.parse(readFileSync(join(installed, "manifest.json"), "utf8"));
  if (manifest.Id !== "JasonKleinberg.Wildfire") throw new Error("Unexpected local mod");
  const { WILDFIRE_QA_BUNDLES: all, WILDFIRE_QA_COMPUTE: compute, WILDFIRE_QA_EFFECTS: effects } = env;
  if (all && (compute || effects)) throw new Error("Choose a complete shader set or individual overrides");
  const shaders = join(probe, "ComputeShaders");
  mkdirSync(shaders, { recursive: true });
  const source = all || join(installed, "ComputeShaders");
  const inputs = { compute: compute || source, diagnostic: source, effects: effects || source, visual: source };
  for (const [kind, folder] of Object.entries(inputs)) {
    const name = `wildfire_${kind}_mac`;
    for (const file of [name, name + ".manifest"]) copyFileSync(join(folder, file), join(shaders, file));
    console.log(`Local ${kind} bundle`, checksum(join(shaders, name)), folder);
  }

  const origin = all ? "one supplied shader set" : compute || effects ? "individual shader overrides" : "installed shaders";
  const Description = `Local QA from ${checkout} with ${origin}.`;
  const Version = playtestSeries + ".0";
  writeFileSync(join(probe, "manifest.json"), JSON.stringify({ ...manifest, Version, Description }, null, 2));
  console.log("Wildfire", Version, Description);
}
