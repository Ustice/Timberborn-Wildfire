import { copyFileSync, mkdirSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { stagePlayerObserver } from "../field/player";
import { layout, launch, newTrial } from "../forest/launch";
import { checksum } from "../forest/session";

const [source, ...extra] = Bun.argv.slice(2);
if (!source?.endsWith(".timber") || extra.length || !Bun.env.WILDFIRE_QA_PACKAGE)
  throw new Error("Expected a private settlement with exposed wanderers and a player build");
const seal = checksum(source);
const name = newTrial();
const path = join(layout.runs, name);
console.log("Trial", path);
mkdirSync(path);
mkdirSync(join(path, "copy"));
const copy = join(path, "copy", name + ".timber");
copyFileSync(source, copy);
if (checksum(copy) !== seal) throw new Error("Copy changed");
writeFileSync(join(path, "season"), "1");
writeFileSync(join(path, "idle-fire"), "1");
stagePlayerObserver(path, "season");
await launch(name, "Following exposed idle beavers.");
if (checksum(copy) !== seal || checksum(source) !== seal) throw new Error("Input changed");
const audit = Bun.spawnSync(["python3", "-B", join(import.meta.dir, "idle_fire.py"), path],
  { stdout: "inherit", stderr: "inherit" });
if (!audit.success) throw new Error("Idle fire replay could not be verified");
