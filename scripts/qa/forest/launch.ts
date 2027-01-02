import { requireGameAndEditorClosed, requireIdle, running, trackTimberborn, waitForTimberbornExit } from "./mac-session";
import { installedBuild, checkStartup, checkRecorderStartup, saveDirectory } from "./steam";
import { managedGame } from "./managed-game";
import { copyFileSync, existsSync, readFileSync, writeFileSync } from "node:fs";
import { homedir } from "node:os";
import { join, resolve } from "node:path";
import { verifyProjections } from "./verify-projections";
import { install, preservePrelaunchMirrors, requireStaged, restore, type TrialStart } from "./session";

export const root = resolve(import.meta.dir, "../../..");
const home = homedir();
const library = join(home, "Library");
const game = join(home, "Documents/Timberborn");
const locks = join(library, "Application Support/Timberborn/WildfireQA/locks");
export const layout = {
  requireClosed: requireGameAndEditorClosed,
  mod: join(game, "Mods/Wildfire"),
  saves: join(game, "ExperimentalSaves"),
  lock: join(locks, "build-deploy.lock"),
  runs: join(root, "artifacts/grove/drills"),
};
const log = join(library, "Logs/Mechanistry/Timberborn/Player.log");

export function newTrial() {
  requireIdle();
  if (existsSync(layout.lock)) throw new Error("Shared QA lock is held");
  if (!running("steam_osx")) throw new Error("Start Steam first");
  return "QA-Wildfire-" + crypto.randomUUID().replaceAll("-", "");
}

type LaunchOptions = {
  setup?: () => () => void;
  start?: TrialStart;
  payload?: "wildfire" | "recorder";
};

export async function launch(name: string, instructions: string, options: LaunchOptions = {}) {
  const { setup, start = "copy", payload = "wildfire" } = options;
  const path = join(layout.runs, name);
  requireIdle();
  const requested = Bun.env.WILDFIRE_QA_BRANCH;
  const steam = join(library, "Application Support/Steam/steamapps");
  const build = (branch: string) => ({
    ...installedBuild(readFileSync(join(steam, "appmanifest_1062090.acf"), "utf8"), branch),
    ...managedGame(join(steam, "common/Timberborn/Timberborn.app/Contents/Resources/Data")),
  });
  const before = requested === undefined ? undefined : build(requested);
  const saves = saveDirectory(layout.saves, before?.branch);
  const gameRunning = trackTimberborn();
  const waitForExit = () => console.warn("Quit Timberborn to finish restoring the original mod.");
  process.on("SIGINT", waitForExit);
  process.on("SIGTERM", waitForExit);
  install(layout, name, start, before?.branch);
  let undo: (() => void) | undefined;
  try {
    // Give Documents synchronization a chance to surface conflicts before
    // Timberborn enumerates the mod. Reject later drift even if recovery succeeds.
    await Bun.sleep(12000);
    requireIdle();
    const waitWhileIdle = async () => {
      await Bun.sleep(2500);
      requireIdle();
    };
    if (await preservePrelaunchMirrors(layout, name, waitWhileIdle)) {
      console.warn("Archived verified Documents copies before launch. Rechecking the full installation.");
      await waitWhileIdle();
    }
    requireStaged(layout, name);
    requireIdle();
    undo = setup?.();
    const launch = Bun.spawnSync(["/usr/bin/open", "steam://rungameid/1062090"]);
    if (!launch.success) throw new Error("Steam launch failed");
    for (let i = 0; i < 120 && !gameRunning(); i++) await Bun.sleep(500);
    if (!gameRunning()) throw new Error("No Timberborn process appeared");
    console.log(instructions);
    await waitForTimberbornExit(gameRunning);
    copyFileSync(log, join(path, "game.log"));
    requireStaged(layout, name);
  } finally {
    await waitForTimberbornExit(gameRunning);
    try { undo?.(); }
    finally { restore(layout, name); }
    console.log("Original mod verified. The disposable save is back in the trial folder.");
  }
  if (before) {
    const after = build(before.branch);
    if (before.build !== after.build || before.manifest !== after.manifest)
      throw new Error("Steam changed the installation during the trial");
    if (before.managedSha256 !== after.managedSha256)
      throw new Error("Game assemblies changed during the trial");
    const target = start === "new" ? name : join(saves, name, name + ".timber");
    const verify = payload === "recorder" ? checkRecorderStartup : checkStartup;
    const observed = verify(readFileSync(join(path, "game.log"), "utf8"), target);
    const receipt = { ...before, ...observed };
    writeFileSync(join(path, "steam-build.json"), JSON.stringify(receipt), { flag: "wx" });
    console.log("Steam startup", receipt);
  }
  if (Bun.env.WildfireVerifyProjection?.toLowerCase() === "true") {
    const counts = verifyProjections(await Bun.file(join(path, "game.log")).text());
    console.log("Independent checks including shutdown", counts);
  }
  return saves;
}
