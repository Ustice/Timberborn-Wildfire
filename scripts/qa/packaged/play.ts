import { copyFileSync, cpSync, mkdirSync, readFileSync } from "node:fs";
import { join, resolve } from "node:path";
import { validateTimberbornModArtifact } from "../../release-package-validation";
import { isolateRecorder } from "../baseline/isolate";
import { launch, layout, newTrial } from "../forest/launch";
import { checksum, inventory, requireArchivedProbe } from "../forest/session";
import { checkPackageSave, checkPackageSession } from "./audit";

// Stage the extracted player files exactly as shipped. Loading and quitting are
// ordinary menu actions, with no extra assembly to trigger or observe gameplay.
function checkpoint(args: string[]) {
  if (args.length === 1 && args[0] === "--new") return;
  const [parent, file] = args;
  if (args.length !== 2 || !/^QA-Wildfire-[a-f0-9]{32}$/.test(parent) ||
      !/^(?:copy\/)?[a-zA-Z0-9-]+\.timber$/.test(file))
    throw new Error("Use --new or provide a completed trial ID and checkpoint filename");
  const previous = join(layout.runs, parent);
  requireArchivedProbe(previous);
  const source = join(previous, file);
  return { source, seal: checksum(source) };
}

const dir = Bun.env.WILDFIRE_QA_PACKAGE;
if (!dir) throw new Error("Set WILDFIRE_QA_PACKAGE to the extracted Wildfire folder");
const name = newTrial();
const input = checkpoint(Bun.argv.slice(2));
const artifact = validateTimberbornModArtifact(dir, "Wildfire");
const packageSeal = inventory(dir);
const path = join(layout.runs, name);
const probe = join(path, "probe");
const copy = join(path, "copy", name + ".timber");
console.log("Trial", path);
mkdirSync(path);
if (input) {
  mkdirSync(join(path, "copy"));
  copyFileSync(input.source, copy);
  if (checksum(copy) !== input.seal) throw new Error("Checkpoint changed during staging");
}
cpSync(dir, probe, { recursive: true, errorOnExist: true, force: false });
if (inventory(probe) !== packageSeal) throw new Error("Package staging mismatch");
const action = input ? "Load game and select" : "Choose New game and name the settlement";
const saves = await launch(name, `Enable only Wildfire. ${action} ${name}, save as package and quit.`,
  { setup: () => isolateRecorder(path), start: input ? "copy" : "new" });
requireArchivedProbe(path);
if (input && (checksum(copy) !== input.seal || checksum(input.source) !== input.seal))
  throw new Error("The original or disposable checkpoint changed");
if (inventory(probe) !== packageSeal) throw new Error("Packaged mod changed");
const manual = join(path, "copy", "package.timber");
checkPackageSave(manual, artifact.manifest);
const log = readFileSync(join(path, "game.log"), "utf8");
console.log(checkPackageSession(log, artifact, input ? join(saves, name, name + ".timber") : name));
// The native log and mod list can both look healthy with a damaged snapshot.
// Decode the manual save using the same trusted player DLLs we just staged.
if (inventory(dir) !== packageSeal) throw new Error("Extracted package changed during play");
const saved = Bun.spawnSync(["dotnet", "run", "--project", join(import.meta.dir, "save"), "-c", "Release", "--", manual], {
  env: { ...Bun.env, WILDFIRE_QA_PACKAGE: resolve(dir) }, stdout: "inherit", stderr: "inherit",
});
if (!saved.success) throw new Error("Packaged save verification failed");
console.log("Checked", artifact.fileCount, "files from package", packageSeal);
