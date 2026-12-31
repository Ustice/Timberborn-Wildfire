import { lstatSync, readFileSync } from "node:fs";
import { basename, join } from "node:path";

// This receipt identifies the build in a closed recording. Its entries still
// have to reproduce the exact inventory digest in the launcher's journal.
export function missingAssemblies(folder: string, staged: string) {
  const marker = join(folder, "recorded-assemblies.json");
  const entry = lstatSync(marker, { throwIfNoEntry: false });
  if (!entry) return;
  if (!entry.isFile() || lstatSync(join(folder, "original"), { throwIfNoEntry: false }))
    throw new Error("Expected a closed recording");
  const receipt: unknown = JSON.parse(readFileSync(marker, "utf8"));
  if (!receipt || typeof receipt !== "object" ||
      !("trial" in receipt) || receipt.trial !== basename(folder) || !/^QA-Wildfire-[a-f0-9]{32}$/.test(receipt.trial) ||
      !("staged" in receipt) || receipt.staged !== staged ||
      !("assemblies" in receipt) || !receipt.assemblies || typeof receipt.assemblies !== "object" ||
      Array.isArray(receipt.assemblies)) throw new Error("Invalid assembly receipt");

  const scripts = join(folder, "probe", "Scripts");
  if (!lstatSync(join(folder, "probe")).isDirectory() || !lstatSync(scripts).isDirectory())
    throw new Error("Missing recorded probe directories");
  const missing = new Map<string, string>();
  if (!Object.keys(receipt.assemblies).length) throw new Error("Empty assembly receipt");
  for (const [name, hash] of Object.entries(receipt.assemblies)) {
    if (!/^[A-Za-z0-9][A-Za-z0-9_.-]*\.dll$/.test(name) || typeof hash !== "string" || !/^[a-f0-9]{64}$/.test(hash))
      throw new Error("Invalid assembly entry");
    // A restored DLL must pass the ordinary inventory check on disk.
    const file = lstatSync(join(scripts, name), { throwIfNoEntry: false });
    if (!file) missing.set(name, hash);
    else if (!file.isFile()) throw new Error("Unexpected assembly path");
  }
  return missing;
}
