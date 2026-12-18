import { createHash } from "node:crypto";
import { readFileSync } from "node:fs";
import { join } from "node:path";

// Steam IDs alone cannot tell us whether a file repair changed local game code.
// Include Unity's manifest and the fixed-length hashes of its DLLs in load order.
export function managedGame(data: string) {
  const read = (relative: string) => {
    try {
      const bytes = readFileSync(join(data, relative));
      if (bytes.length) return bytes;
    } catch { /* Avoid including local paths in branch comparison output. */ }
    throw new Error("Missing, unreadable or empty game assembly or manifest");
  };
  const manifest = read("ScriptingAssemblies.json");
  const invalid = new Error("Invalid game assembly manifest");
  let names: unknown;
  try { names = JSON.parse(manifest.toString("utf8"))?.names; }
  catch { throw invalid; }
  if (!Array.isArray(names) || !names.length) throw invalid;
  const digest = createHash("sha256").update(manifest);
  const seen = new Set<string>();
  for (const name of names) {
    if (typeof name !== "string" || !/^[a-z0-9_+.-]+\.dll$/i.test(name) || seen.has(name.toLowerCase()))
      throw invalid;
    seen.add(name.toLowerCase());
    digest.update(createHash("sha256").update(read(join("Managed", name))).digest());
  }
  return { managedCount: seen.size, managedSha256: digest.digest("hex") };
}
