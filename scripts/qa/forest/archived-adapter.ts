import { createHash } from "node:crypto";
import { cpSync, existsSync, lstatSync, mkdtempSync, readdirSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { basename, dirname, join, resolve } from "node:path";

export const adapterName = "Wildfire.Timberborn.dll";
const assembly = "Scripts/" + adapterName;
const limit = 32 * 1024 ** 2;

function hash(bytes: Buffer) {
  return createHash("sha256").update(bytes).digest("hex");
}

function unpack(folder: string, marker: string) {
  const trial = basename(folder);
  const entry: unknown = JSON.parse(readFileSync(marker, "utf8"));
  if (!/^QA-Wildfire-[a-f0-9]{32}$/.test(trial) || !entry || typeof entry !== "object" ||
      !("trial" in entry) || entry.trial !== trial ||
      !("archive" in entry) || typeof entry.archive !== "string" || !/^group-\d{3}\.tar\.zst$/.test(entry.archive) ||
      !("sha256" in entry) || typeof entry.sha256 !== "string" || !/^[a-f0-9]{64}$/.test(entry.sha256) ||
      !("dll_sha256" in entry) || typeof entry.dll_sha256 !== "string" || !/^[a-f0-9]{64}$/.test(entry.dll_sha256) ||
      !("size" in entry) || typeof entry.size !== "number" || !Number.isSafeInteger(entry.size) ||
      entry.size <= 0 || entry.size > limit)
    throw new Error("Invalid archived adapter receipt");

  // Different batches may both have a group-000. Match the exact archive.
  const root = dirname(dirname(folder));
  for (const store of readdirSync(root, { withFileTypes: true })) {
    if (!store.isDirectory() || !store.name.startsWith("archives-")) continue;
    const pack = join(root, store.name, entry.archive);
    const stat = lstatSync(pack, { throwIfNoEntry: false });
    if (!stat?.isFile() || stat.size > 128 * 1024 ** 2 || hash(readFileSync(pack)) !== entry.sha256) continue;
    // Only the named member's contents reach us. Never extract archive paths.
    // Read past tar padding to EOF. Stopping at the first zero block can
    // close the Mac zstd pipe early or hide another member of the same name.
    const result = Bun.spawnSync(["/usr/bin/tar", "--ignore-zeros", "-xOf", pack, "--", trial + "/probe/" + assembly],
      { maxBuffer: limit, timeout: 30000 });
    if (!result.success) throw new Error("Could not decompress archived adapter");
    const bytes = result.stdout;
    if (bytes.length !== entry.size || hash(bytes) !== entry.dll_sha256)
      throw new Error("Archived adapter differs from its receipt");
    return { bytes, digest: entry.dll_sha256 };
  }
  throw new Error("Missing or changed adapter archive");
}

export function archivedProbe(directory: string) {
  const folder = resolve(directory);
  const marker = join(folder, "archived-adapter.json");
  const probe = join(folder, "probe");
  if (!existsSync(marker) || lstatSync(join(probe, assembly), { throwIfNoEntry: false })) return { probe };
  if (!lstatSync(marker).isFile() || existsSync(join(folder, "original")) ||
      !lstatSync(probe).isDirectory() || !lstatSync(join(probe, "Scripts")).isDirectory())
    throw new Error("Expected a closed archived probe");
  return { probe, packed: unpack(folder, marker) };
}

// A synchronous reader can inspect a complete probe without modifying the
// closed trial, exposing a partial restore to another audit or retaining DLLs.
export function withProbeFiles<T>(directory: string, read: (probe: string, packedDigest?: string) => T) {
  const { probe, packed } = archivedProbe(directory);
  if (!packed) return read(probe);
  const { bytes, digest } = packed;
  const scratch = mkdtempSync(join(tmpdir(), "wildfire-probe-"));
  try {
    const copy = join(scratch, "probe");
    cpSync(probe, copy, {
      recursive: true,
      filter(path) {
        const entry = lstatSync(path);
        if (!entry.isDirectory() && !entry.isFile()) throw new Error("Unsupported archived probe entry");
        return true;
      },
    });
    writeFileSync(join(copy, assembly), bytes, { flag: "wx" });
    return read(copy, digest);
  } finally {
    rmSync(scratch, { recursive: true, force: true });
  }
}
