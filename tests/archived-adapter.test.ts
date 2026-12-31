import { afterEach, expect, test } from "bun:test";
import { execFileSync } from "node:child_process";
import { existsSync, mkdirSync, mkdtempSync, readFileSync, renameSync, rmSync, symlinkSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { checksum, inspectArchivedProbe, inventory, requireArchivedProbe } from "../scripts/qa/forest/session";

const name = "QA-Wildfire-" + "a".repeat(32);
const roots: string[] = [];
afterEach(() => {
  for (const root of roots.splice(0)) rmSync(root, { recursive: true });
});

function fixture() {
  const root = mkdtempSync(join(tmpdir(), "wildfire-archive-"));
  roots.push(root);
  const runs = join(root, "drills");
  const folder = join(runs, name);
  const probe = join(folder, "probe");
  const store = join(root, "archives-test");
  for (const dir of [store, join(probe, "Scripts"), join(folder, "completed-lock")]) mkdirSync(dir, { recursive: true });
  const observer = join(probe, "Scripts/SeasonObserver.dll");
  const member = name + "/probe/Scripts/Wildfire.Timberborn.dll";
  const dll = join(runs, member);
  writeFileSync(observer, "observer");
  writeFileSync(join(probe, "Scripts/Z.dll"), "last");
  writeFileSync(dll, "adapter");
  const journal = { task: "forest-drill", name, pid: 1, original: "0".repeat(64), staged: inventory(probe) };
  writeFileSync(join(folder, "completed-lock/lock.json"), JSON.stringify(journal));
  const archive = "group-001.tar.zst";
  const pack = join(store, archive);
  writeFileSync(pack, Bun.zstdCompressSync(execFileSync("/usr/bin/tar", ["-cf", "-", "-C", runs, member])));
  const entry = { archive, trial: name, size: 7, sha256: checksum(pack), dll_sha256: checksum(dll) };
  const marker = join(folder, "archived-adapter.json");
  writeFileSync(marker, JSON.stringify(entry));
  rmSync(dll);
  return { folder, probe, marker, entry, observer, dll, pack, journal };
}

test("an archived DLL satisfies the original journal only for a read-only replay", () => {
  const { folder, probe, marker, entry, dll, journal } = fixture();
  expect(requireArchivedProbe(folder)).toBe(entry.dll_sha256);
  expect(existsSync(dll)).toBe(false);
  expect(inventory(probe)).not.toBe(journal.staged);
  expect(JSON.parse(readFileSync(marker, "utf8"))).toEqual(entry);
  writeFileSync(dll, "changed");
  expect(() => requireArchivedProbe(folder)).toThrow("Archived probe differs");
  expect(readFileSync(dll, "utf8")).toBe("changed");
});

test("digest-only replay verifies the full sorted inventory without writing a scratch probe", () => {
  const { folder, probe, observer, entry } = fixture();
  const last = join(probe, "Scripts/Z.dll");

  const previous = process.env.TMPDIR;
  try {
    process.env.TMPDIR = observer; // A regular file cannot contain a temporary directory.
    expect(requireArchivedProbe(folder)).toBe(entry.dll_sha256);
    writeFileSync(last, "changed");
    expect(() => requireArchivedProbe(folder)).toThrow("Archived probe differs");
  } finally {
    if (previous === undefined) delete process.env.TMPDIR;
    else process.env.TMPDIR = previous;
  }
});

test("archive verification rejects tampered receipts, packs and unrelated trial changes", () => {
  const { folder, marker, entry, observer, dll, pack } = fixture();
  for (const edit of [{ trial: "wrong" }, { archive: "../group-001.tar.zst" },
    { size: 8 }, { dll_sha256: "0".repeat(64) }, { sha256: "0".repeat(64) }]) {
    writeFileSync(marker, JSON.stringify({ ...entry, ...edit }));
    expect(() => requireArchivedProbe(folder)).toThrow();
  }
  writeFileSync(marker, JSON.stringify(entry));
  writeFileSync(observer, "changed");
  expect(() => requireArchivedProbe(folder)).toThrow("Archived probe differs");
  writeFileSync(observer, "observer");
  writeFileSync(pack, "broken");
  expect(() => requireArchivedProbe(folder)).toThrow();
  expect(existsSync(dll)).toBe(false);
});

test("a packed adapter must contribute to the exact Scripts directory in the journal", () => {
  const { folder, probe, journal } = fixture();
  // Case-insensitive filesystems can resolve Scripts even if the recorded name differs.
  renameSync(join(probe, "Scripts"), join(probe, "scripts"));
  journal.staged = inventory(probe);
  writeFileSync(join(folder, "completed-lock/lock.json"), JSON.stringify(journal));
  expect(() => requireArchivedProbe(folder)).toThrow();
});

test("a linked Scripts folder cannot receive extracted files", () => {
  const { folder, probe, dll } = fixture();
  const scripts = join(probe, "Scripts");
  renameSync(scripts, join(folder, "outside"));
  symlinkSync(join(folder, "outside"), scripts, "dir");
  expect(() => requireArchivedProbe(folder)).toThrow();
  expect(existsSync(dll)).toBe(false);
});

test("a failing package reader leaves neither a scratch probe nor a changed trial", () => {
  const { folder, dll, marker, probe } = fixture();
  let scratch = "";
  expect(() => inspectArchivedProbe(folder, copy => {
    scratch = copy;
    expect(copy).not.toBe(probe);
    expect(readFileSync(join(copy, "Scripts/Wildfire.Timberborn.dll"), "utf8")).toBe("adapter");
    throw new Error("Package check failed");
  })).toThrow("Package check failed");
  expect(existsSync(scratch)).toBe(false);
  expect(existsSync(dll)).toBe(false);
  expect(existsSync(marker)).toBe(true);
  mkdirSync(join(folder, "original"));
  expect(() => requireArchivedProbe(folder)).toThrow("closed archived probe");
});

test("tar padding cannot hide a second copy of the requested adapter", () => {
  const { pack, entry, marker, folder, dll } = fixture();
  const tar = Bun.zstdDecompressSync(readFileSync(pack));
  writeFileSync(pack, Bun.zstdCompressSync(Buffer.concat([tar, Buffer.alloc(65536), tar])));
  writeFileSync(marker, JSON.stringify({ ...entry, sha256: checksum(pack) }));
  expect(() => requireArchivedProbe(folder)).toThrow();
  expect(existsSync(dll)).toBe(false);
});
