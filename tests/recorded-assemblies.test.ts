import { afterEach, expect, test } from "bun:test";
import { mkdirSync, mkdtempSync, rmSync, symlinkSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { checksum, inspectArchivedProbe, inventory, requireArchivedProbe } from "../scripts/qa/forest/session";

const name = "QA-Wildfire-" + "a".repeat(32);
const roots: string[] = [];
afterEach(() => {
  for (const root of roots.splice(0)) rmSync(root, { recursive: true, force: true });
});

function fixture() {
  const root = mkdtempSync(join(tmpdir(), "wildfire-recording-"));
  roots.push(root);
  const folder = join(root, name);
  const probe = join(folder, "probe");
  const scripts = join(probe, "Scripts");
  mkdirSync(scripts, { recursive: true });
  mkdirSync(join(folder, "completed-lock"));
  const observer = join(scripts, "SeasonObserver.dll");
  const adapter = join(scripts, "Wildfire.Timberborn.dll");
  writeFileSync(observer, "observer");
  writeFileSync(adapter, "adapter");
  writeFileSync(join(scripts, "Wildfire.Core.dll"), "core");
  writeFileSync(join(scripts, "Z.txt"), "last");
  const staged = inventory(probe);
  const journal = { task: "forest-drill", name, pid: 1, original: "0".repeat(64), staged };
  writeFileSync(join(folder, "completed-lock/lock.json"), JSON.stringify(journal));
  const assemblies = { "SeasonObserver.dll": checksum(observer), "Wildfire.Timberborn.dll": checksum(adapter) };
  const receipt = { trial: name, staged, assemblies };
  const marker = join(folder, "recorded-assemblies.json");
  writeFileSync(marker, JSON.stringify(receipt));
  rmSync(adapter);
  rmSync(observer);
  return { folder, probe, scripts, observer, adapter, receipt, marker };
}

test("closed replay includes the recorded DLLs in their original order, live checks require actual bytes", () => {
  const { folder, probe, adapter, observer, receipt } = fixture();
  expect(requireArchivedProbe(folder)).toEqual(receipt.assemblies);
  expect(inventory(probe)).not.toBe(receipt.staged);
  expect(() => inspectArchivedProbe(folder, () => true)).toThrow("Archived probe differs");
  writeFileSync(observer, "observer");
  expect(requireArchivedProbe(folder)).toEqual({ "Wildfire.Timberborn.dll": receipt.assemblies["Wildfire.Timberborn.dll"] });
  writeFileSync(adapter, "adapter");
  expect(inspectArchivedProbe(folder, inventory)).toBe(receipt.staged);
  writeFileSync(adapter, "changed");
  expect(() => requireArchivedProbe(folder)).toThrow();
});

test("a receipt never hides a changed, linked or missing file", () => {
  const { folder, scripts, adapter } = fixture();
  const extra = join(scripts, "Z.txt");
  symlinkSync(extra, adapter);
  expect(() => requireArchivedProbe(folder)).toThrow();
  rmSync(adapter);
  writeFileSync(extra, "changed");
  expect(() => requireArchivedProbe(folder)).toThrow();
  rmSync(scripts, { recursive: true });
  expect(() => requireArchivedProbe(folder)).toThrow();
});

test("receipts are bound to completed trials and can substitute only named DLLs", () => {
  const { folder, receipt, marker } = fixture();
  for (const patch of [
    { trial: "other" }, { staged: "a".repeat(64) }, { assemblies: {} },
    { assemblies: { "SeasonObserver.dll": "bad" } },
    { assemblies: { ...receipt.assemblies, "Z.txt": "a".repeat(64) } },
    { assemblies: { ...receipt.assemblies, "../extra.dll": "a".repeat(64) } },
    { assemblies: { ...receipt.assemblies, "SeasonObserver.dll": "a".repeat(64) } },
  ]) {
    writeFileSync(marker, JSON.stringify({ ...receipt, ...patch }));
    expect(() => requireArchivedProbe(folder)).toThrow();
  }
  writeFileSync(marker, JSON.stringify(receipt));
  mkdirSync(join(folder, "original"));
  expect(() => requireArchivedProbe(folder)).toThrow();
});
