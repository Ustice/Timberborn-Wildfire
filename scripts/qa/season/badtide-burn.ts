import { copyFileSync, mkdirSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { stagePlayerObserver } from "../field/player";
import { layout, launch, newTrial } from "../forest/launch";
import { checksum } from "../forest/session";

const fixtures = {
  bank: {
    marker: "runoff",
    checkpoint: "day-453",
    seal: "90fc18aea56135d32f43da79f50af898edfc7862dad9b8185c6b2a6c3d4c776c",
    message: "Watching ash along a returning badtide.",
  },
  burn: {
    marker: "badtide-burn",
    checkpoint: "end",
    seal: "20b52c5bdff0e9d9a2cced59e89ed706707126f70e1bebb53744f65341994820",
    message: "Reviewing a dry oak on newly contaminated soil.",
  },
  soap: {
    marker: "badtide-soap",
    checkpoint: "end",
    seal: "93e86e8832b7af165b9aaaea9f88c317dee71f5ae9d194360fb22786deb48728",
    message: "Watching a controlled burn supply the Herbalist.",
  },
  resume: {
    marker: "badtide-soap",
    checkpoint: "delivery",
    seal: "2d1195c45efa25a696b98754657dd681429bb4b20b76bb33c875944889770a29",
    message: "Following an ash carrier after reloading.",
  },
};

const [parent, mode = "burn", ...extra] = Bun.argv.slice(2);
if ((mode !== "bank" && mode !== "burn" && mode !== "soap" && mode !== "resume") ||
    !/^QA-Wildfire-[a-f0-9]{32}$/.test(parent ?? "") || extra.length || !Bun.env.WILDFIRE_QA_PACKAGE)
  throw new Error("Expected an archived trial, optional bank, burn, soap or resume mode and a player package");
if (mode === "bank" && !Bun.env.WILDFIRE_QA_BRANCH)
  throw new Error("Set WILDFIRE_QA_BRANCH for the bank replay's Steam receipt");
const { checkpoint, marker, seal, message } = fixtures[mode];
const source = join(layout.runs, parent, checkpoint + ".timber");
if (checksum(source) !== seal) throw new Error("Expected the original badtide checkpoint");
const name = newTrial();
const path = join(layout.runs, name);
console.log("Trial", path);
mkdirSync(path);
mkdirSync(join(path, "copy"));
const copy = join(path, "copy", name + ".timber");
copyFileSync(source, copy);
if (checksum(copy) !== seal) throw new Error("Copy changed");
writeFileSync(join(path, "season"), "455");
writeFileSync(join(path, marker), mode);
stagePlayerObserver(path, "season");
await launch(name, message);
if (checksum(copy) !== seal || checksum(source) !== seal) throw new Error("Input changed");
const check = mode === "bank" ? "ash_bank.py" : "badtide_roots.py";
const audit = Bun.spawnSync(["python3", "-B", join(import.meta.dir, check), path],
  { stdout: "inherit", stderr: "inherit" });
if (!audit.success) throw new Error(`Badtide ${mode} review failed`);
