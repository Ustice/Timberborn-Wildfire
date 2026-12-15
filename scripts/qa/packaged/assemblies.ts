import { copyFileSync, mkdirSync, mkdtempSync, readFileSync, rmSync } from "node:fs";
import { join, resolve } from "node:path";
import { validateTimberbornModArtifact } from "../../release-package-validation";

// Use only a trusted local package. This executes its managed code without
// installing anything or touching the live game, editor or save folders.
const root = resolve(import.meta.dir, "../../..");
const source = Bun.env.WILDFIRE_QA_PACKAGE;
if (!source) throw new Error("Set WILDFIRE_QA_PACKAGE to the extracted Wildfire folder");
const folder = resolve(source);
const artifact = validateTimberbornModArtifact(folder, "Wildfire");
const project = "Wildfire.Timberborn.Tests";
const artifacts = join(root, "artifacts");
mkdirSync(artifacts, { recursive: true });
const scratch = mkdtempSync(join(artifacts, "packaged-tests-"));

function dotnet(...args: string[]) {
  const result = Bun.spawnSync(["dotnet", ...args], { cwd: root, stdout: "inherit", stderr: "inherit" });
  if (result.exitCode !== 0) throw new Error(`dotnet ${args[0]} failed with exit code ${result.exitCode}`);
}

try {
  // Compile the harness with the same command defaults as a player build.
  // Keep test data access relative to the checkout and leave developer DLLs alone.
  dotnet("build", join("tests", project), "-c", "Release", "-o", scratch,
    "-p:WildfireDevelopmentQa=false", "-p:WildfireReleasePackage=true");
  console.log(`Testing Wildfire ${artifact.manifest.Version} from ${folder}`);
  for (const dll of ["Wildfire.Core.dll", "Wildfire.Timberborn.dll"]) {
    const input = join(folder, "Scripts", dll);
    const target = join(scratch, dll);
    rmSync(target, { force: true });
    rmSync(target.replace(/\.dll$/, ".pdb"), { force: true });
    copyFileSync(input, target);
    const expected = readFileSync(input);
    if (!expected.equals(readFileSync(target))) throw new Error(`Assembly mismatch for ${dll}`);
    console.log(dll, new Bun.CryptoHasher("sha256").update(expected).digest("hex"));
  }
  dotnet("vstest", join(scratch, `${project}.dll`));
} finally {
  rmSync(scratch, { force: true, recursive: true });
}
