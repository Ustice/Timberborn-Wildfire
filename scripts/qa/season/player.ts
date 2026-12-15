import { copyFileSync, mkdirSync, writeFileSync } from "node:fs";
import { dirname, join, resolve } from "node:path";
import { validateTimberbornModArtifact } from "../../release-package-validation";
import { root } from "../forest/launch";
import { checksum } from "../forest/session";

// Keep the package intact. Only the private observer comes from this checkout.
export function stagePlayerSeason(path: string) {
  const source = Bun.env.WILDFIRE_QA_PACKAGE;
  if (!source?.trim()) throw new Error("Set WILDFIRE_QA_PACKAGE to the extracted Wildfire folder");
  const kit = resolve(source);
  const { files } = validateTimberbornModArtifact(kit, "Wildfire");
  const probe = join(path, "probe");
  mkdirSync(probe);
  const hashes: Record<string, string> = {};
  for (const name of files) {
    const input = join(kit, name);
    const output = join(probe, name);
    mkdirSync(dirname(output), { recursive: true });
    hashes[name] = checksum(input);
    copyFileSync(input, output);
    if (checksum(output) !== hashes[name]) throw new Error("Package copy changed");
  }
  const build = join(path, "build");
  const result = Bun.spawnSync(["dotnet", "build", join(root, "scripts/qa/season/SeasonObserver.csproj"),
    "--nologo", "-c", "Release", "-p:ForestDrill=" + path, "-p:PlayerPackage=" + probe, "-o", build],
    { stdout: "inherit", stderr: "inherit" });
  if (!result.success) throw new Error("Packaged observer build failed");
  for (const name of ["Wildfire.Core.dll", "Wildfire.Timberborn.dll"]) {
    if (checksum(join(build, name)) !== hashes["Scripts/" + name])
      throw new Error("Observer compiled with an unexpected assembly");
  }
  copyFileSync(join(build, "SeasonObserver.dll"), join(probe, "Scripts/SeasonObserver.dll"));
  writeFileSync(join(path, "player-package.json"), JSON.stringify(hashes), { flag: "wx" });
}
