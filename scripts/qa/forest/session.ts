import { createHash } from "node:crypto";
import { existsSync, lstatSync, mkdirSync, readdirSync, readFileSync, renameSync, writeFileSync } from "node:fs";
import { basename, dirname, join } from "node:path";
import { processExists } from "./mac-session";
import { missingAssemblies } from "./recorded-assemblies";
import { type Branch, saveDirectory } from "./steam";

export function checksum(file: string) {
  return createHash("sha256").update(readFileSync(file)).digest("hex");
}

export function inventory(folder: string) {
  return digestTree(folder);
}

// During Mac trials a sibling such as "Buildings 2" can gain the same
// empty subfolders as "Buildings". Permit only directory names already
// present on the original side. Never follow a link or ignore a file.
function mirrorsDirectoriesOnly(copy: string, original: string): boolean {
  if (!lstatSync(copy).isDirectory() || !lstatSync(original, { throwIfNoEntry: false })?.isDirectory()) return false;
  return readdirSync(copy).every(name => mirrorsDirectoriesOnly(join(copy, name), join(original, name)));
}

// A synchronized Documents folder can put numbered copies of the previous
// installation beside a probe. Only a byte-identical original is eligible.
// The remaining tree still has to match the entire staged hash.
function originalCopy(backup: string, relative: string, name: string, siblings: string[], file: string) {
  // The suffix can advance even after the previous copy has disappeared.
  const plain = name.replace(/ (?:[2-9]|[1-9]\d+)(?=\.[^.]+$|$)/, "");
  const numbered = plain !== name && siblings.includes(plain);
  const symbols = relative === "Scripts" && /^Wildfire\.(Core|Timberborn)\.pdb$/.test(name) &&
    siblings.includes(name.replace(/\.pdb$/, ".dll"));
  if (!numbered && !symbols) return false;
  const previous = join(backup, relative, plain);
  return lstatSync(previous, { throwIfNoEntry: false })?.isFile() && checksum(file) === checksum(previous);
}

type SyncCheck = { backup: string; mirrors?: string[] };
type TreeMode = SyncCheck | { recorded: Map<string, string> };

// Use the same evidence for prelaunch and recovery. Never discount
// these entries in an active game or a completed trial's inventory.
function verifiedMirror(sync: SyncCheck, relative: string, name: string, siblings: string[], path: string) {
  const entry = lstatSync(path);
  if (entry.isFile()) return originalCopy(sync.backup, relative, name, siblings, path);
  if (!entry.isDirectory() || !name.endsWith(" 2") || !siblings.includes(name.slice(0, -2))) return false;
  if (mirrorsDirectoriesOnly(path, path.slice(0, -2))) return true;
  const original = join(sync.backup, relative, name.slice(0, -2));
  return lstatSync(original, { throwIfNoEntry: false })?.isDirectory() && inventory(path) === inventory(original);
}

function digestTree(folder: string, mode?: TreeMode) {
  const sync = mode && "backup" in mode ? mode : undefined;
  const recorded = mode && "recorded" in mode ? mode.recorded : undefined;
  if (!lstatSync(folder).isDirectory()) throw new Error("Expected a local directory at " + folder);
  const digest = createHash("sha256");
  function visit(relative: string) {
    const names = readdirSync(join(folder, relative));
    // Only closed replays can supply missing entries in Scripts.
    const scripts = relative === "Scripts" ? recorded : undefined;
    if (scripts) {
      for (const name of scripts.keys()) {
        if (names.includes(name)) throw new Error("Assembly appeared during replay verification");
        names.push(name);
      }
    }
    for (const name of names.sort()) {
      const key = join(relative, name);
      const saved = scripts?.get(name);
      if (saved) {
        digest.update(key + "\0").update(saved);
        continue;
      }
      const path = join(folder, key);
      if (sync && verifiedMirror(sync, relative, name, names, path)) {
        sync.mirrors?.push(key);
        continue;
      }
      const entry = lstatSync(path);
      digest.update(key + "\0");
      if (entry.isFile()) digest.update(checksum(path));
      else if (entry.isDirectory()) visit(key);
      else throw new Error("Unsupported mod entry " + key);
    }
  }
  visit("");
  return digest.digest("hex");
}

type Layout = { mod: string; saves: string; lock: string; runs: string; requireClosed(): void };
function readJournal(path: string, name: string) {
  const record: unknown = JSON.parse(readFileSync(path, "utf8"));
  if (!record || typeof record !== "object" || !("task" in record) || record.task !== "forest-drill" ||
    !("name" in record) || record.name !== name || !("pid" in record) || typeof record.pid !== "number" ||
    !Number.isSafeInteger(record.pid) || record.pid <= 0 ||
    !("original" in record) || typeof record.original !== "string" || !/^[a-f0-9]{64}$/.test(record.original) ||
    !("staged" in record) || typeof record.staged !== "string" || !/^[a-f0-9]{64}$/.test(record.staged)) {
    throw new Error("Not our lock or missing recovery data");
  }
  const branch = "branch" in record ? record.branch : "experimental";
  if (branch !== "public" && branch !== "experimental") throw new Error("Invalid save branch");
  return { pid: record.pid, original: record.original, staged: record.staged, branch } as const;
}

function locations(layout: Layout, name: string, branch?: Branch) {
  if (!/^QA-Wildfire-[a-f0-9]{32}$/.test(name)) throw new Error("Invalid drill name");
  const dir = join(layout.runs, name);
  return {
    dir,
    backup: join(dir, "original"),
    stage: join(dir, "probe"),
    copy: join(dir, "copy"),
    settlement: join(saveDirectory(layout.saves, branch), name),
    record: join(layout.lock, "lock.json"),
  };
}

function move(from: string, to: string) {
  if (existsSync(to)) throw new Error("Would overwrite " + to);
  renameSync(from, to);
}

// All writes after acquiring the lock are same-volume renames. A partially
// staged game can use the same restore path as a completed one.
export type TrialStart = "copy" | "new";

export function install(layout: Layout, name: string, start: TrialStart = "copy", branch?: Branch) {
  const p = locations(layout, name, branch);
  // Staging a probe can take longer than another launcher needs to start.
  // Avoid recording that temporary install as the player's original.
  if (existsSync(layout.lock)) throw new Error("Timberborn QA is busy");
  const journal = {
    task: "forest-drill", pid: process.pid, name, branch,
    original: inventory(layout.mod), staged: inventory(p.stage),
  };
  // New Game creates its own directory only after the naming prompt.
  const preparedSave = start === "new" ? !existsSync(p.copy) : existsSync(join(p.copy, name + ".timber"));
  if (existsSync(p.settlement) || existsSync(p.backup) || !preparedSave) {
    throw new Error("Expected one fresh disposable copy");
  }
  layout.requireClosed();
  const prepared = join(p.dir, "lock.json");
  writeFileSync(prepared, JSON.stringify(journal, null, 2), { flag: "wx" });
  // mkdir, unlike rename, cannot replace somebody else's empty lock.
  mkdirSync(layout.lock);
  try {
    if (inventory(layout.mod) !== journal.original) throw new Error("Installation changed while acquiring the QA lock");
    layout.requireClosed();
    move(prepared, p.record);
    if (start === "copy") move(p.copy, p.settlement);
    move(layout.mod, p.backup);
    move(p.stage, layout.mod);
    if (inventory(layout.mod) !== journal.staged) throw new Error("Staged probe differs");
  } catch (error) {
    if (existsSync(p.record)) restore(layout, name);
    else move(layout.lock, join(p.dir, "unwritten-lock"));
    throw error;
  }
}

function ownedBackup(layout: Layout, name: string) {
  const p = locations(layout, name);
  const journal = readJournal(p.record, name);
  if (journal.pid !== process.pid || inventory(p.backup) !== journal.original)
    throw new Error("Cannot verify ownership of the staged trial");
  return { p, journal };
}

// Wait for Documents to finish copying the previous installation.
// Only a complete match of the remaining probe permits any moves.
// Wait only before launch. Never retry a partial move or accept drift.
function preflight(layout: Layout, name: string) {
  const { p, journal } = ownedBackup(layout, name);
  const mirrors: string[] = [];
  try {
    if (inventory(layout.mod) === journal.staged) return mirrors;
    if (digestTree(layout.mod, { backup: p.backup, mirrors }) === journal.staged && mirrors.length) return mirrors;
  } catch (error) {
    // A file can disappear between readdir and lstat during synchronization.
    if (!(error instanceof Error && "code" in error && error.code === "ENOENT")) throw error;
  }
  return null;
}

export async function preservePrelaunchMirrors(layout: Layout, name: string, waitWhileIdle: () => Promise<void>) {
  let mirrors = preflight(layout, name);
  for (let retry = 0; !mirrors && retry < 6; retry++) {
    await waitWhileIdle();
    mirrors = preflight(layout, name);
  }
  if (!mirrors) throw new Error("Trial installation changed before launch");
  if (!mirrors.length) return false;
  layout.requireClosed();
  const { p } = ownedBackup(layout, name);
  const archive = join(p.dir, "sync-before-launch");
  mkdirSync(archive);
  for (const key of mirrors) {
    const destination = join(archive, key);
    mkdirSync(dirname(destination), { recursive: true });
    const source = join(layout.mod, key);
    const siblings = readdirSync(dirname(source));
    if (!verifiedMirror({ backup: p.backup }, dirname(key), basename(key), siblings, source))
      throw new Error("Synchronized copy changed during preflight");
    move(source, destination);
  }
  requireStaged(layout, name);
  return true;
}

export function requireStaged(layout: Layout, name: string) {
  const journal = readJournal(locations(layout, name).record, name);
  if (journal.pid !== process.pid || inventory(layout.mod) !== journal.staged)
    throw new Error("Trial installation changed. Discarding this run.");
}

// Recovery can preserve extra files. A closed lock alone is insufficient
// evidence that the game ran with the exact probe we built.
function stagedProbe(folder: string) {
  return readJournal(join(folder, "completed-lock", "lock.json"), basename(folder)).staged;
}

// Package inspection must still open every original file.
export function inspectArchivedProbe<T>(folder: string, read: (probe: string) => T) {
  const probe = join(folder, "probe");
  if (inventory(probe) !== stagedProbe(folder)) throw new Error("Archived probe differs from staged installation");
  return read(probe);
}

export function requireArchivedProbe(folder: string) {
  const staged = stagedProbe(folder);
  const recorded = missingAssemblies(folder, staged);
  if (digestTree(join(folder, "probe"), recorded && { recorded }) !== staged)
    throw new Error("Archived probe differs from staged installation");
  if (recorded?.size) return Object.fromEntries(recorded);
}

export function restore(layout: Layout, name: string) {
  // Recovery must still find the copy after a restart or another Steam switch.
  const journal = readJournal(locations(layout, name).record, name);
  const p = locations(layout, name, journal.branch);
  if (!existsSync(p.dir)) throw new Error("Recover from the worktree that started the drill");
  if (journal.pid !== process.pid && processExists(journal.pid))
    throw new Error("The drill launcher is still running");
  if (existsSync(p.backup)) {
    if (inventory(p.backup) !== journal.original) throw new Error("Original mod backup differs");
    const staged = existsSync(layout.mod);
    if (staged && inventory(layout.mod) !== journal.staged) {
      if (digestTree(layout.mod, { backup: p.backup }) !== journal.staged) throw new Error("Another mod replaced the probe");
      console.warn("Verified all probe files. Preserving extra copies in the private trial archive.");
    }
    // Steam can reopen the game while a synchronized installation is being hashed.
    // Keep both mod renames together so an interrupted recovery remains resumable.
    layout.requireClosed();
    if (staged) move(layout.mod, p.stage);
    move(p.backup, layout.mod);
  }
  if (inventory(layout.mod) !== journal.original) throw new Error("Restored mod differs");
  layout.requireClosed();
  if (!existsSync(p.copy) && existsSync(p.settlement)) move(p.settlement, p.copy);
  move(layout.lock, join(p.dir, "completed-lock"));
}
