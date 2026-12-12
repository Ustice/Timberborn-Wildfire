// Synthetic components only. Never install a mod, start the game or open player saves.
import { existsSync, mkdirSync, mkdtempSync, readFileSync } from "node:fs";
import { homedir } from "node:os";
import { join, resolve } from "node:path";

const root = resolve(import.meta.dir, "../../..");
const project = join(root, "src/Wildfire.Unity/UnityBatchmodeProject");
const editor = Bun.env.WILDFIRE_UNITY_EXECUTABLE ?? "/Applications/Unity/Hub/Editor/6000.3.6f1/Unity.app/Contents/MacOS/Unity";
const support = join(homedir(), "Library/Application Support");
const managed = Bun.env.TIMBERBORN_MANAGED ?? join(support, "Steam/steamapps/common/Timberborn/Timberborn.app/Contents/Resources/Data/Managed");
const lock = join(support, "Timberborn/WildfireQA/locks/build-deploy.lock");

function requireIdle() {
  if (existsSync(lock)) throw new Error("Shared QA lock is held");
  for (const name of ["Timberborn", "Unity"]) {
    const result = Bun.spawnSync(["pgrep", "-x", name]);
    if (result.exitCode !== 1) throw new Error("Cannot establish an idle session for " + name);
  }
}

function run(command: string[], env: Record<string, string> = {}) {
  const result = Bun.spawnSync(command, { cwd: root, env: { ...Bun.env, ...env }, stdout: "inherit", stderr: "inherit" });
  if (!result.success) throw new Error(command[0] + " failed");
}

if (process.platform !== "darwin") throw new Error("The local QA session check requires macOS");
requireIdle();
const base = join(root, "artifacts/grove");
mkdirSync(base, { recursive: true });
const output = mkdtempSync(join(base, "native-"));
console.log("Native bench", output);
const build = join(output, "build");
run(["dotnet", "build", join(import.meta.dir, "NativeBench.csproj"), "--nologo", "-o", build,
  "-p:TimberbornManagedPath=" + managed]);
for (const phase of ["save", "load", "verify"]) {
  requireIdle();
  const log = join(output, phase + ".log");
  run([editor, "-batchmode", "-nographics", "-quit", "-projectPath", project, "-executeMethod",
    "Wildfire.Playground.NativeBenchRunner.Run", "-logFile", log], {
    NATIVE_ROUTES: join(import.meta.dir, "../field/crew.csv"),
    NATIVE_PHASE: phase, NATIVE_OUTPUT: output, TIMBERBORN_MANAGED: managed, NATIVE_BENCH: join(build, "Wildfire.Timberborn.UnityTests.dll"),
  });
  const text = readFileSync(log, "utf8");
  if (!text.includes("BENCH complete " + phase) || /Exception:|error CS/.test(text)) throw new Error("See " + log);
  console.log(text.split("\n").filter(line => line.startsWith("BENCH ")).join("\n"));
}
run(["python3", "-B", join(import.meta.dir, "audit.py"), output], { TIMBERBORN_MANAGED: managed });
