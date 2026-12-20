// Synthetic components only. Never install a mod, start the game or open player saves.
import { requireIdle } from "../forest/mac-session";
import { existsSync, mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { homedir } from "node:os";
import { join, resolve } from "node:path";
import { validateTimberbornModArtifact } from "../../release-package-validation";

const root = resolve(import.meta.dir, "../../..");
const project = join(root, "src/Wildfire.Unity/UnityBatchmodeProject");
const editor = Bun.env.WILDFIRE_UNITY_EXECUTABLE ?? "/Applications/Unity/Hub/Editor/6000.3.6f1/Unity.app/Contents/MacOS/Unity";
const support = join(homedir(), "Library/Application Support");
const managed = Bun.env.TIMBERBORN_MANAGED ?? join(support, "Steam/steamapps/common/Timberborn/Timberborn.app/Contents/Resources/Data/Managed");
const lock = join(support, "Timberborn/WildfireQA/locks/build-deploy.lock");

function requireAvailable() {
  if (existsSync(lock)) throw new Error("Shared QA lock is held");
  requireIdle();
}

function run(command: string[], env: Record<string, string> = {}) {
  const result = Bun.spawnSync(command, { cwd: root, env: { ...Bun.env, ...env }, stdout: "inherit", stderr: "inherit" });
  if (!result.success) throw new Error(command[0] + " failed");
}

if (process.platform !== "darwin") throw new Error("The local QA session check requires macOS");
requireAvailable();
const source = Bun.env.WILDFIRE_QA_PACKAGE;
if (source !== undefined && !source.trim()) throw new Error("Expected an extracted Wildfire folder");
const player = source ? resolve(source) : "";
if (player) {
  const artifact = validateTimberbornModArtifact(player, "Wildfire");
  console.log(`Testing Wildfire ${artifact.manifest.Version} from ${player}`);
}
const base = join(root, "artifacts/grove");
mkdirSync(base, { recursive: true });
const output = mkdtempSync(join(base, "native-"));
console.log("Native bench", output);
const build = join(output, "build");
run(["dotnet", "build", join(import.meta.dir, "NativeBench.csproj"), "--nologo", "-o", build,
  "-p:TimberbornManagedPath=" + managed, "-p:PlayerPackage=" + player]);
if (player) {
  for (const dll of ["Wildfire.Core.dll", "Wildfire.Timberborn.dll"]) {
    const original = readFileSync(join(player, "Scripts", dll));
    if (!original.equals(readFileSync(join(build, dll)))) throw new Error("Assembly mismatch for " + dll);
    console.log(dll, new Bun.CryptoHasher("sha256").update(original).digest("hex"));
  }
}
for (const phase of ["save", "load", "verify"]) {
  requireAvailable();
  const log = join(output, phase + ".log");
  const scorch = phase === "save" ? player : "";
  run([editor, "-batchmode", ...(scorch ? [] : ["-nographics"]), "-quit", "-projectPath", project, "-executeMethod",
    "Wildfire.Playground.NativeBenchRunner.Run", "-logFile", log], {
    SCORCH_PACKAGE: scorch, NATIVE_ROUTES: join(import.meta.dir, "../field/crew.csv"),
    NATIVE_PHASE: phase, NATIVE_OUTPUT: output, TIMBERBORN_MANAGED: managed, NATIVE_BENCH: join(build, "Wildfire.Timberborn.UnityTests.dll"),
  });
  const text = readFileSync(log, "utf8");
  if (!text.includes("BENCH complete " + phase) || /Exception:|error CS|Destroy may not be called|Shader error/.test(text)) throw new Error("See " + log);
  console.log(text.split("\n").filter(line => line.startsWith("BENCH ")).join("\n"));
}
run(["python3", "-B", join(import.meta.dir, "audit.py"), output], { TIMBERBORN_MANAGED: managed });
// Only the three editor processes need this private compilation. Keep
// failure output intact and retain the exact assembly identities on success.
const assemblies = ["Wildfire.Core", "Wildfire.Timberborn", "Wildfire.Timberborn.UnityTests"];
const hashes = assemblies.map(name => {
  const file = name + ".dll";
  return new Bun.CryptoHasher("sha256").update(readFileSync(join(build, file))).digest("hex") + "  " + file;
});
writeFileSync(join(output, "SHA256.txt"), hashes.join("\n") + "\n");
rmSync(build, { recursive: true });
