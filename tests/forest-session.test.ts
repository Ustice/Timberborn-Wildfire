import { afterEach, expect, test } from "bun:test";
import { existsSync, mkdirSync, mkdtempSync, readFileSync, renameSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { install, inventory, preservePrelaunchMirrors, requireArchivedProbe, requireStaged, restore } from "../scripts/qa/forest/session";
import { stageRecorderDirectories } from "../scripts/qa/baseline/isolate";

const name = "QA-Wildfire-" + "a".repeat(32);
const temp: string[] = [];
function setup() {
  const path = mkdtempSync(join(tmpdir(), "drill-test-"));
  temp.push(path);
  const layout = {
    mod: join(path, "Wildfire"), saves: join(path, "saves"), lock: join(path, "lock"), runs: path,
    requireClosed() {},
  };
  const run = join(path, name);
  for (const d of [layout.mod, layout.saves, join(run, "copy"), join(run, "probe")]) mkdirSync(d, { recursive: true });
  writeFileSync(join(layout.mod, "manifest.json"), "normal");
  writeFileSync(join(run, "probe", "manifest.json"), "probe");
  writeFileSync(join(run, "copy", name + ".timber"), "disposable");
  return { layout, run, before: inventory(layout.mod) };
}

afterEach(() => {
  for (const dir of temp.splice(0)) rmSync(dir, { recursive: true });
});

test("restore verifies the original and archives only this trial and its autosaves", () => {
  const { layout, run, before } = setup();
  writeFileSync(join(layout.saves, "player"), "keep");
  install(layout, name);
  expect(inventory(layout.mod)).not.toBe(before);
  writeFileSync(join(layout.saves, name, "auto"), "new");
  restore(layout, name);
  expect(inventory(layout.mod)).toBe(before);
  expect(existsSync(layout.lock)).toBe(false);
  requireArchivedProbe(run);
  expect(readFileSync(join(run, "copy", "auto"), "utf8")).toBe("new");
  expect(readFileSync(join(layout.saves, "player"), "utf8")).toBe("keep");
});

test("reopening during a slow inventory leaves the live install and disposable save alone", () => {
  const { layout, run, before } = setup();
  const busy = () => { throw new Error("Game reopened"); };
  expect(() => install({ ...layout, requireClosed: busy }, name)).toThrow("Game reopened");
  expect(existsSync(layout.lock)).toBe(false);
  expect(inventory(layout.mod)).toBe(before);

  install(layout, name);
  const staged = inventory(layout.mod);
  expect(() => restore({ ...layout, requireClosed: busy }, name)).toThrow("Game reopened");
  expect(inventory(layout.mod)).toBe(staged);
  expect(inventory(join(run, "original"))).toBe(before);

  // A restart after the mod swap must still block the disposable save move.
  const reopened = { ...layout, requireClosed() { if (!existsSync(join(run, "original"))) busy(); } };
  expect(() => restore(reopened, name)).toThrow("Game reopened");
  expect(inventory(layout.mod)).toBe(before);
  expect(existsSync(join(layout.saves, name))).toBe(true);
  expect(existsSync(layout.lock)).toBe(true);
  restore(layout, name);
  expect(existsSync(layout.lock)).toBe(false);
  expect(existsSync(join(run, "copy", name + ".timber"))).toBe(true);
});

test("a shared QA lock prevents any installation even when empty", () => {
  const { layout, before } = setup();
  mkdirSync(layout.lock);
  expect(() => install(layout, name)).toThrow();
  expect(existsSync(layout.lock)).toBe(true);
  expect(inventory(layout.mod)).toBe(before);
  expect(existsSync(join(layout.saves, name))).toBe(false);
});

test("recovery handles interruption between the two mod renames", () => {
  const { layout, run, before } = setup();
  install(layout, name);
  renameSync(layout.mod, join(run, "probe"));
  restore(layout, name);
  expect(inventory(layout.mod)).toBe(before);
  expect(existsSync(layout.lock)).toBe(false);
});

test("a changed installation or a different owner blocks recovery", () => {
  const { layout, run, before } = setup();
  install(layout, name);
  expect(() => restore(layout, name.slice(0,-1)+"b")).toThrow();
  writeFileSync(join(layout.mod, "foreign"), "other");
  expect(() => restore(layout, name)).toThrow("Another mod");
  expect(inventory(join(run, "original"))).toBe(before);
  expect(existsSync(layout.lock)).toBe(true);
});

test("do not touch another settlement or accept a path as a name", () => {
  const { layout, before } = setup();
  mkdirSync(join(layout.saves, name));
  expect(() => install(layout, "../x")).toThrow();
  expect(() => install(layout, name)).toThrow();
  expect(inventory(layout.mod)).toBe(before);
  expect(existsSync(layout.lock)).toBe(false);
});

test("archive empty numbered copies intact only when the remaining probe matches exactly", () => {
  const { layout, run, before } = setup();
  mkdirSync(join(run, "probe", "Characters", "Beaver"), { recursive: true });
  install(layout, name);
  mkdirSync(join(layout.mod, "Characters", "Beaver 2"));
  const observed = inventory(layout.mod);
  restore(layout, name);
  expect(inventory(join(run, "probe"))).toBe(observed);
  expect(() => requireArchivedProbe(run)).toThrow("Archived probe differs");
  expect(inventory(layout.mod)).toBe(before);
  expect(existsSync(layout.lock)).toBe(false);
});

for (const change of ["no sibling", "nonempty", "different file", "backup"]) {
  test("empty copy fallback rejects " + change, () => {
    const { layout, run } = setup();
    if (change !== "no sibling") mkdirSync(join(run, "probe", "Beaver"));
    install(layout, name);
    const extra = join(layout.mod, "Beaver 2");
    mkdirSync(extra);
    if (change === "nonempty") writeFileSync(join(extra, "file"), "keep");
    if (change === "different file") writeFileSync(join(layout.mod, "manifest.json"), "changed");
    if (change === "backup") mkdirSync(join(run, "original", "Beaver 2"));
    const observed = inventory(layout.mod);
    expect(() => restore(layout, name)).toThrow();
    expect(inventory(layout.mod)).toBe(observed);
    expect(existsSync(layout.lock)).toBe(true);
  });
}

test("recovery retains a duplicate directory tree containing only empty matching folders", () => {
  const { layout, run, before } = setup();
  mkdirSync(join(run, "probe", "Buildings", "FireResponse"), { recursive: true });
  install(layout, name);
  mkdirSync(join(layout.mod, "Buildings 2", "FireResponse"), { recursive: true });
  const staged = inventory(layout.mod);
  restore(layout, name);
  expect(inventory(join(run, "probe"))).toBe(staged);
  expect(inventory(layout.mod)).toBe(before);
  expect(existsSync(layout.lock)).toBe(false);
});

test("recover a complete synchronized original folder but reject altered content and trial evidence", () => {
  const { layout, run } = setup();
  for (const dir of [layout.mod, join(run, "probe")]) {
    mkdirSync(join(dir, "Sprites", "Goods"), { recursive: true });
    writeFileSync(join(dir, "Sprites", "Goods", "ash.png"), dir === layout.mod ? "old" : "new");
  }
  const original = inventory(layout.mod);
  install(layout, name);
  const copy = join(layout.mod, "Sprites", "Goods 2");
  mkdirSync(copy);
  writeFileSync(join(copy, "ash.png"), "alien");
  expect(() => restore(layout, name)).toThrow("Another mod");
  writeFileSync(join(copy, "ash.png"), "old");
  expect(() => requireStaged(layout, name)).toThrow();
  const observed = inventory(layout.mod);
  restore(layout, name);
  expect(inventory(layout.mod)).toBe(original);
  expect(inventory(join(run, "probe"))).toBe(observed);
  expect(() => requireArchivedProbe(run)).toThrow("Archived probe differs");
});

for (const changed of ["new directory", "nested file"]) {
  test("nested folder recovery rejects a " + changed, () => {
    const { layout, run } = setup();
    mkdirSync(join(run, "probe", "Buildings", "FireResponse"), { recursive: true });
    install(layout, name);
    const copy = join(layout.mod, "Buildings 2", "FireResponse");
    mkdirSync(copy, { recursive: true });
    if (changed === "nested file") writeFileSync(join(copy, "keep"), "untouched");
    else mkdirSync(join(copy, "Unmatched"));
    const staged = inventory(layout.mod);
    expect(() => restore(layout, name)).toThrow();
    expect(inventory(layout.mod)).toBe(staged);
    expect(existsSync(layout.lock)).toBe(true);
  });
}

for (const drift of ["original copies", "foreign DLL", "foreign symbols", "changed probe"]) {
  test("synchronized trial rejects evidence and protects files with " + drift, () => {
    const { layout, run } = setup();
    const scripts = join(layout.mod, "Scripts");
    mkdirSync(scripts);
    writeFileSync(join(scripts, "Wildfire.Core.dll"), "original");
    writeFileSync(join(scripts, "Wildfire.Core.pdb"), "symbols");
    const original = inventory(layout.mod);
    mkdirSync(join(run, "probe", "Scripts"));
    writeFileSync(join(run, "probe", "Scripts", "Wildfire.Core.dll"), "test");
    install(layout, name);
    requireStaged(layout, name);
    writeFileSync(join(scripts, "Wildfire.Core 2.dll"), drift === "foreign DLL" ? "unknown" : "original");
    writeFileSync(join(scripts, "Wildfire.Core.pdb"), drift === "foreign symbols" ? "unknown" : "symbols");
    if (drift === "changed probe") writeFileSync(join(scripts, "Wildfire.Core.dll"), "changed");
    expect(() => requireStaged(layout, name)).toThrow("Trial installation changed");
    const observed = inventory(layout.mod);
    if (drift === "original copies") {
      restore(layout, name);
      expect(inventory(join(run, "probe"))).toBe(observed);
      expect(inventory(layout.mod)).toBe(original);
      expect(existsSync(layout.lock)).toBe(false);
    } else {
      expect(() => restore(layout, name)).toThrow("Another mod");
      expect(inventory(layout.mod)).toBe(observed);
      expect(inventory(join(run, "original"))).toBe(original);
      expect(existsSync(layout.lock)).toBe(true);
    }
  });
}

test("restore preserves later Documents copies without qualifying a changed probe", () => {
  const { layout, run } = setup();
  writeFileSync(join(layout.mod, "wildfire_compute_mac"), "old");
  writeFileSync(join(run, "probe", "wildfire_compute_mac"), "current");
  const original = inventory(layout.mod);
  install(layout, name);
  writeFileSync(join(layout.mod, "manifest 3.json"), "normal");
  const bundle = join(layout.mod, "wildfire_compute_mac 10");
  writeFileSync(bundle, "current");
  expect(() => restore(layout, name)).toThrow("Another mod");

  writeFileSync(bundle, "old");
  const observed = inventory(layout.mod);
  expect(() => requireStaged(layout, name)).toThrow("Trial installation changed");
  restore(layout, name);
  expect(inventory(layout.mod)).toBe(original);
  expect(inventory(join(run, "probe"))).toBe(observed);
  expect(() => requireArchivedProbe(run)).toThrow("Archived probe differs");
});

test("New Game reserves an unused name and archives only the newly created settlement", () => {
  const { layout, run, before } = setup();
  expect(() => install(layout, name, "new")).toThrow();
  rmSync(join(run, "copy"), { recursive: true });
  const settlement = join(layout.saves, name);
  mkdirSync(settlement);
  expect(() => install(layout, name, "new")).toThrow();
  rmSync(settlement, { recursive: true });
  install(layout, name, "new");
  expect(existsSync(settlement)).toBe(false);
  mkdirSync(settlement);
  writeFileSync(join(settlement, "package.timber"), "created by the game");
  restore(layout, name);
  expect(inventory(layout.mod)).toBe(before);
  expect(readFileSync(join(run, "copy", "package.timber"), "utf8")).toBe("created by the game");
});

test("the restore journal remembers a public trial without touching Experimental saves", () => {
  const { layout, run, before } = setup();
  const stable = join(layout.runs, "Saves");
  layout.saves = join(layout.runs, "ExperimentalSaves");
  mkdirSync(layout.saves);
  mkdirSync(stable, { recursive: true });
  mkdirSync(join(layout.saves, name));
  writeFileSync(join(layout.saves, name, "player"), "keep");
  install(layout, name, "copy", "public");
  expect(existsSync(join(stable, name, name + ".timber"))).toBe(true);
  restore(layout, name);
  expect(inventory(layout.mod)).toBe(before);
  expect(existsSync(join(stable, name))).toBe(false);
  expect(readFileSync(join(run, "copy", name + ".timber"), "utf8")).toBe("disposable");
  expect(readFileSync(join(layout.saves, name, "player"), "utf8")).toBe("keep");
});

test("empty mirror trees can be moved aside before the game starts", async () => {
  const { layout, run, before } = setup();
  mkdirSync(join(run, "probe", "Buildings", "FireResponse", "Inner"), { recursive: true });
  install(layout, name);
  const noWait = async () => { throw new Error("unexpected wait"); };
  expect(await preservePrelaunchMirrors(layout, name, noWait)).toBe(false);
  const extra = join("Buildings", "FireResponse 2", "Inner");
  mkdirSync(join(layout.mod, extra), { recursive: true });
  expect(() => requireStaged(layout, name)).toThrow();
  expect(await preservePrelaunchMirrors(layout, name, noWait)).toBe(true);
  expect(existsSync(join(run, "sync-before-launch", extra))).toBe(true);
  requireStaged(layout, name);
  restore(layout, name);
  expect(inventory(layout.mod)).toBe(before);
  requireArchivedProbe(run);
});

test("recorder stages nested empty folders so Documents mirrors can be preserved without copying mod files", async () => {
  const { layout, run } = setup();
  const source = join(layout.mod, "Buildings", "FireResponse");
  mkdirSync(source, { recursive: true });
  writeFileSync(join(source, "bell.json"), "private");
  const before = inventory(layout.mod);
  stageRecorderDirectories(layout.mod, join(run, "probe"));
  install(layout, name);
  expect(existsSync(source)).toBe(true);
  expect(existsSync(join(source, "bell.json"))).toBe(false);
  const extra = join("Buildings 2", "FireResponse");
  mkdirSync(join(layout.mod, extra), { recursive: true });
  expect(await preservePrelaunchMirrors(layout, name, async () => { throw new Error("Unexpected retry"); })).toBe(true);
  expect(existsSync(join(run, "sync-before-launch", extra))).toBe(true);
  requireStaged(layout, name);
  restore(layout, name);
  expect(inventory(layout.mod)).toBe(before);
  requireArchivedProbe(run);
});

test("preflight leaves every directory in place on unrelated drift or unverified file content", async () => {
  for (const drift of ["changed manifest", "extra file", "different tree"]) {
    const { layout, run } = setup();
    mkdirSync(join(run, "probe", "Scripts"));
    install(layout, name);
    const extra = join(layout.mod, "Scripts 2");
    mkdirSync(extra);
    if (drift === "extra file") writeFileSync(join(extra, "x"), "content");
    if (drift === "different tree") mkdirSync(join(extra, "Unknown"));
    if (drift === "changed manifest") writeFileSync(join(layout.mod, "manifest.json"), "new");
    const before = inventory(layout.mod);
    let waits = 0;
    await expect(preservePrelaunchMirrors(layout, name, async () => { waits++; })).rejects.toThrow("installation changed");
    expect(waits).toBe(6);
    expect(inventory(layout.mod)).toBe(before);
    expect(existsSync(join(run, "sync-before-launch"))).toBe(false);
  }
});

test("wait for Documents to settle without moving any unverified files", async () => {
  const { layout, run, before } = setup();
  mkdirSync(join(run, "probe", "Scripts"));
  install(layout, name);
  const extra = join(layout.mod, "Scripts 2");
  mkdirSync(extra);
  const file = join(extra, "temporary.dll");
  writeFileSync(file, "syncing");
  let waits = 0;
  const archived = await preservePrelaunchMirrors(layout, name, async () => {
    expect(readFileSync(file, "utf8")).toBe("syncing");
    expect(existsSync(join(run, "sync-before-launch"))).toBe(false);
    if (++waits === 2) rmSync(file);
  });
  expect(waits).toBe(2);
  expect(archived).toBe(true);
  requireStaged(layout, name);
  restore(layout, name);
  expect(inventory(layout.mod)).toBe(before);
  requireArchivedProbe(run);
});

test("prelaunch preserves only proven original copies and checks the whole probe again", async () => {
  const { layout, run } = setup();
  for (const folder of [layout.mod, join(run, "probe")]) {
    mkdirSync(join(folder, "Music"));
    writeFileSync(join(folder, "Music", "bank.wav"), folder === layout.mod ? "old" : "new");
  }
  const before = inventory(layout.mod);
  install(layout, name);
  const copy = join(layout.mod, "Music", "bank 3.wav");
  writeFileSync(copy, "old");
  const extra = join(layout.mod, "Music 2");
  mkdirSync(extra);
  writeFileSync(join(extra, "bank.wav"), "foreign");
  await expect(preservePrelaunchMirrors(layout, name, async () => {})).rejects.toThrow("installation changed");
  expect(existsSync(copy)).toBe(true);
  writeFileSync(join(extra, "bank.wav"), "old");
  writeFileSync(copy, "new");
  await expect(preservePrelaunchMirrors(layout, name, async () => {})).rejects.toThrow("installation changed");
  expect(existsSync(extra)).toBe(true);
  writeFileSync(copy, "old");
  expect(await preservePrelaunchMirrors(layout, name, async () => {})).toBe(true);
  const archive = join(run, "sync-before-launch");
  expect(readFileSync(join(archive, "Music 2", "bank.wav"), "utf8")).toBe("old");
  expect(readFileSync(join(archive, "Music", "bank 3.wav"), "utf8")).toBe("old");
  requireStaged(layout, name);
  restore(layout, name);
  expect(inventory(layout.mod)).toBe(before);
  requireArchivedProbe(run);
});

test("a busy installer cannot supply the next trial's original inventory", () => {
  const { layout, run, before } = setup();
  mkdirSync(layout.lock);
  writeFileSync(join(layout.lock, "lock.json"), "other trial");
  expect(() => install(layout, name)).toThrow(/busy/);
  expect(existsSync(join(run, "lock.json"))).toBe(false);
  expect(readFileSync(join(layout.lock, "lock.json"), "utf8")).toBe("other trial");
  expect(inventory(layout.mod)).toBe(before);
});

test("a copy that changes before quarantine stays in place", async () => {
  const { layout } = setup();
  install(layout, name);
  const file = join(layout.mod, "manifest 2.json");
  writeFileSync(file, "normal");
  const during = { ...layout, requireClosed() { writeFileSync(file, "different"); } };
  await expect(preservePrelaunchMirrors(during, name, async () => {})).rejects.toThrow("copy changed");
  expect(readFileSync(file, "utf8")).toBe("different");
});

test("an install changed while taking the lock stays untouched", () => {
  const { layout, run } = setup();
  const file = join(layout.mod, "manifest.json");
  const changed = { ...layout, requireClosed() { writeFileSync(file, "replacement"); } };
  expect(() => install(changed, name)).toThrow("Installation changed");
  expect(readFileSync(file, "utf8")).toBe("replacement");
  expect(existsSync(join(run, "original"))).toBe(false);
  expect(existsSync(join(run, "copy", name + ".timber"))).toBe(true);
  expect(existsSync(layout.lock)).toBe(false);
});

test("a changed backup invalidates the prelaunch copy check", async () => {
  const { layout, run } = setup();
  install(layout, name);
  const copy = join(layout.mod, "manifest 2.json");
  writeFileSync(copy, "normal");
  const during = { ...layout, requireClosed() { writeFileSync(join(run, "original", "extra"), "unexpected"); } };
  await expect(preservePrelaunchMirrors(during, name, async () => {})).rejects.toThrow("ownership");
  expect(existsSync(copy)).toBe(true);
});
