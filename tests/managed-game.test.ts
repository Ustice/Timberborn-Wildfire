import { expect, test } from "bun:test";
import { mkdirSync, mkdtempSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { managedGame } from "../scripts/qa/forest/managed-game";

test("branch evidence follows actual listed DLL bytes even when metadata and file lengths match", () => {
  const data = mkdtempSync(join(tmpdir(), "wildfire-managed-"));
  try {
    const manifest = join(data, "ScriptingAssemblies.json");
    const dll = join(data, "Managed", "Game.dll");
    mkdirSync(join(data, "Managed"));
    writeFileSync(manifest, JSON.stringify({ names: ["Game.dll"] }));
    expect(() => managedGame(data)).toThrow("Missing");
    writeFileSync(dll, "");
    expect(() => managedGame(data)).toThrow("empty");
    writeFileSync(dll, "first");
    const before = managedGame(data);
    expect(before.managedCount).toBe(1);
    expect(before.managedSha256).toMatch(/^[a-f0-9]{64}$/);
    writeFileSync(join(data, "Managed", "unused.dll"), "unused");
    expect(managedGame(data)).toEqual(before);
    writeFileSync(dll, "other");
    expect(managedGame(data).managedSha256).not.toBe(before.managedSha256);
    for (const names of [[], [null], ["Game.dll", "GAME.dll"], ["../Game.dll"], ["Game.txt"]]) {
      writeFileSync(manifest, JSON.stringify({ names }));
      expect(() => managedGame(data)).toThrow("Invalid");
    }
  } finally {
    rmSync(data, { recursive: true, force: true });
  }
});
