import type { ArtifactSummary, ValidatedReleaseManifest } from "../../release-package-validation";
import { basename } from "node:path";

// Only accept readiness in the session that opened this specific copy. A previous
// Player.log, an earlier world or a second mod can otherwise hide a startup failure.
export function checkPackageSession(log: string, artifact: Pick<ArtifactSummary, "manifest" | "requiredBundles">, copy: string) {
  const text = log.replaceAll("\r\n", "\n");
  const mods = [...text.matchAll(/^Modded: true[^\n]*\n((?:- [^\n]*\n)+)/gm)];
  if (mods.length !== 1 || mods[0][1].trim() !== `- ${artifact.manifest.Name} (v${artifact.manifest.Version})`)
    throw new Error("Expected the packaged Wildfire mod alone");
  if (/Exception:|^wildfire_\w+_(?:failed|failure|invalid)\b|^wildfire_timberborn_runtime_initialize_completed status=unsupported/m.test(text))
    throw new Error("Review native errors in the private trial archive");
  const opened = [...text.matchAll(/^Opening file: (.+)$/gm)];
  if (opened.length !== 1 || opened[0][1] !== copy || opened[0].index < mods[0].index)
    throw new Error("Expected a single load of the disposable colony");
  const session = text.slice(opened[0].index);
  const ready = session.match(/^wildfire_timberborn_runtime_initialize_completed status=ready width=\d+ height=\d+ depth=\d+/m);
  if (!ready) throw new Error("The packaged simulator did not report ready");
  const bundles = new Set(Array.from(session.matchAll(/^wildfire_timberborn_\w+_loaded bundle=(\S+)/gm), m => m[1]));
  for (const bundle of artifact.requiredBundles)
    if (!bundles.has(bundle)) throw new Error("Failed to load " + bundle);
  if (!/^wildfire_tool_buttons_installed\b/m.test(session)) throw new Error("Missing Wildfire tools");

  const saves = session.slice(ready.index).split(/^Saving game to /m).slice(1);
  const name = basename(copy, ".timber");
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
