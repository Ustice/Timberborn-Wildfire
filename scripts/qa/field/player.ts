import { copyFileSync, mkdirSync, unlinkSync, writeFileSync } from "node:fs";
import { dirname, join, resolve } from "node:path";
import { validateTimberbornModArtifact } from "../../release-package-validation";
import { root } from "../forest/launch";
import { checksum } from "../forest/session";

export const observers = {
  bell: "BellObserver", warden: "WardenObserver", burn: "BurnObserver",
  automation: "SensorObserver", season: "SeasonObserver",
} as const;

// Keep the package intact. Only the private observer comes from this checkout.
export function stagePlayerObserver(path: string, trial: keyof typeof observers) {
  const observer = observers[trial];
  if (Bun.env.WILDFIRE_QA_COMPUTE || Bun.env.WILDFIRE_QA_EFFECTS)
    throw new Error("Use the packaged bundles or unset WILDFIRE_QA_PACKAGE for a custom bundle trial");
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
  const result = Bun.spawnSync(["dotnet", "build", join(root, "scripts/qa", trial, observer + ".csproj"),
    "--nologo", "-c", "Release", "-p:WildfireReleasePackage=true", "-p:ForestDrill=" + path, "-p:PlayerPackage=" + probe, "-o", build],
    { stdout: "inherit", stderr: "inherit" });
  if (!result.success) throw new Error("Packaged observer build failed");
  for (const name of ["Wildfire.Core.dll", "Wildfire.Timberborn.dll"]) {
    if (checksum(join(build, name)) !== hashes["Scripts/" + name])
      throw new Error("Observer compiled with an unexpected assembly");
    // The exact packaged DLL already lives in the archived probe.
    unlinkSync(join(build, name));
  }
  copyFileSync(join(build, observer + ".dll"), join(probe, "Scripts", observer + ".dll"));
  writeFileSync(join(path, "player-package.json"), JSON.stringify(hashes), { flag: "wx" });
}
