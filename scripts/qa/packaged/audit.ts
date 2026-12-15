import type { ArtifactSummary, ValidatedReleaseManifest } from "../../release-package-validation";
import { basename } from "node:path";

// Native New Game opens no save. Check the world origin and the exact name
// entered at the prompt before accepting any subsequent save as evidence.
function worldSession(text: string, target: string) {
  const opened = [...text.matchAll(/^Opening file: (.+)$/gm)];
  const starts = [...text.matchAll(/^Starting new game at /gm)];
  if (/^QA-Wildfire-[a-f0-9]{32}$/.test(target)) {
    if (opened.length || starts.length !== 1) throw new Error("Expected a single New Game");
    const session = text.slice(starts[0].index);
    if (!/^wildfire_owned_runtime_initialized origin=new_world tick=0 /m.test(session) ||
        !session.split("\n").includes("Initialized SettlementReference to " + target))
      throw new Error("Expected a fresh disposable settlement");
    return session;
  }
  if (starts.length || opened.length !== 1 || opened[0][1] !== target)
    throw new Error("Expected a single load of the disposable colony");
  return text.slice(opened[0].index);
}

export function checkPackageSession(log: string, artifact: Pick<ArtifactSummary, "manifest" | "requiredBundles">, target: string) {
  const text = log.replaceAll("\r\n", "\n");
  const mods = [...text.matchAll(/^Modded: true[^\n]*\n((?:- [^\n]*\n)+)/gm)];
  if (mods.length !== 1 || mods[0][1].trim() !== `- ${artifact.manifest.Name} (v${artifact.manifest.Version})`)
    throw new Error("Expected the packaged Wildfire mod alone");
  if (/Exception:|^wildfire_\w+_(?:failed|failure|invalid)\b|^wildfire_timberborn_runtime_initialize_completed status=unsupported/m.test(text))
    throw new Error("Review native errors in the private trial archive");
  const session = worldSession(text.slice(mods[0].index), target);
  const ready = session.match(/^wildfire_timberborn_runtime_initialize_completed status=ready width=\d+ height=\d+ depth=\d+/m);
  if (!ready) throw new Error("The packaged simulator did not report ready");
  const bundles = new Set(Array.from(session.matchAll(/^wildfire_timberborn_\w+_loaded bundle=(\S+)/gm), m => m[1]));
  for (const bundle of artifact.requiredBundles)
    if (!bundles.has(bundle)) throw new Error("Failed to load " + bundle);
  if (!/^wildfire_tool_buttons_installed\b/m.test(session)) throw new Error("Missing Wildfire tools");

  const saves = session.slice(ready.index).split(/^Saving game to /m).slice(1);
  const name = basename(target, ".timber");
  const save = saves.find(s => s.startsWith(name + " - package at "));
  if (!save || !/^wildfire_timberborn_persistence_saved initialization_state=Ready preserved_original=false\b[\s\S]*^Saved game in /m.test(save))
    throw new Error("Expected a completed manual save named package");
  return ready[0];
}

// An exit autosave can complete even if the manual save was never written.
export function checkPackageSave(file: string, manifest: ValidatedReleaseManifest) {
  const zip = Bun.spawnSync(["/usr/bin/unzip", "-tq", file]);
  if (!zip.success) throw new Error("Missing or corrupt package save");
  const metadata = Bun.spawnSync(["/usr/bin/unzip", "-p", file, "save_metadata.json"]);
  if (!metadata.success) throw new Error("Missing save metadata");
  const { Mods } = JSON.parse(metadata.stdout.toString());
  if (!Array.isArray(Mods) || Mods.length !== 1 || Mods[0]?.Id !== manifest.Id ||
      Mods[0].Version !== manifest.Version || Mods[0].Name !== manifest.Name)
    throw new Error("The saved mod list differs from the packaged build");
}
