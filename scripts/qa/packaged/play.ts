import { copyFileSync, cpSync, mkdirSync, readFileSync } from "node:fs";
import { join } from "node:path";
import { validateTimberbornModArtifact } from "../../release-package-validation";
import { isolateRecorder } from "../baseline/isolate";
import { launch, layout, newTrial } from "../forest/launch";
import { checksum, inventory, requireArchivedProbe } from "../forest/session";
import { checkPackageSave, checkPackageSession } from "./audit";

// Stage the extracted player files exactly as shipped. Loading and quitting are
// ordinary menu actions, with no extra assembly to trigger or observe gameplay.
const [parent, file, ...extra] = Bun.argv.slice(2);
const dir = Bun.env.WILDFIRE_QA_PACKAGE;
if (!dir || !/^QA-Wildfire-[a-f0-9]{32}$/.test(parent ?? "") ||
    !/^(?:copy\/)?[a-zA-Z0-9-]+\.timber$/.test(file ?? "") || extra.length)
  throw new Error("Set WILDFIRE_QA_PACKAGE and provide a completed trial ID and checkpoint filename");
const name = newTrial();
const previous = join(layout.runs, parent);
requireArchivedProbe(previous);
const source = join(previous, file);
const seal = checksum(source);
const artifact = validateTimberbornModArtifact(dir, "Wildfire");
const packageSeal = inventory(dir);
const path = join(layout.runs, name);
const probe = join(path, "probe");
const copy = join(path, "copy", name + ".timber");
console.log("Trial", path);
mkdirSync(path);
mkdirSync(join(path, "copy"));
copyFileSync(source, copy);
cpSync(dir, probe, { recursive: true, errorOnExist: true, force: false });
if (checksum(copy) !== seal || inventory(probe) !== packageSeal) throw new Error("Staging mismatch");
await launch(name, `Enable only Wildfire. Load ${name} via Load game, save as package and quit.`, () => isolateRecorder(path));
requireArchivedProbe(path);
if (checksum(copy) !== seal || checksum(source) !== seal || inventory(probe) !== packageSeal)
  throw new Error("The original, disposable checkpoint or packaged mod changed");
checkPackageSave(join(path, "copy", "package.timber"), artifact.manifest);
const log = readFileSync(join(path, "game.log"), "utf8");
console.log(checkPackageSession(log, artifact, join(layout.saves, name, name + ".timber")));
console.log("Checked", artifact.fileCount, "files from package", packageSeal);
