import { execFileSync } from "node:child_process";
import { existsSync, lstatSync, mkdirSync, mkdtempSync, readFileSync, readdirSync, renameSync, rmSync, writeFileSync } from "node:fs";
import { homedir } from "node:os";
import { join, resolve } from "node:path";
import { layout } from "../qa/forest/launch";
import { requireIdle } from "../qa/forest/mac-session";
import { installedBuild } from "../qa/forest/steam";
import { steamBuild, zipName } from "./channel";

export const root = resolve(import.meta.dir, "../..");
export const store = join(root, "release", "verified");
export const hash = (file: string) => new Bun.CryptoHasher("sha256").update(readFileSync(file)).digest("hex");

export function ensureMac() {
  requireIdle();
  if (existsSync(layout.lock)) throw new Error("Shared QA lock held");
  const acf = join(homedir(), "Library/Application Support/Steam/steamapps/appmanifest_1062090.acf");
  if (installedBuild(readFileSync(acf, "utf8"), "experimental").build !== steamBuild || Bun.env.TIMBERBORN_MANAGED)
    throw new Error("Review the installed Experimental build before publishing another playtest");
}

export function kitFiles(directory: string, version: string) {
  const files = readdirSync(directory);
  const zip = files.find(file => file.endsWith(".zip"));
  if (!zip || files.length !== 3 || !files.includes("playtest.txt") || !files.includes("SHA256.txt"))
    throw new Error("A playtest must contain just the ZIP, guide and checksum");
  const hashes = new Map(files.sort().map(file => {
    const path = join(directory, file);
    if (!lstatSync(path).isFile()) throw new Error("Unexpected playtest file");
    return [file, hash(path)];
  }));
  const digest = hashes.get(zip)!;
  if (zip !== zipName(version, digest) ||
      readFileSync(join(directory, "SHA256.txt"), "utf8") !== digest + "  " + zip + "\n" ||
      hashes.get("playtest.txt") !== hash(join(root, "docs/release/playtest.txt")))
    throw new Error("Playtest contents changed");
  return { directory, hashes, zip };
}

function receipt(directory: string, head: string, version: string) {
  const kit = kitFiles(join(directory, "assets"), version);
  const data = JSON.stringify({ head, version, steamBuild, files: Object.fromEntries(kit.hashes) });
  return { kit, data, file: join(directory, "passed.json") };
}

// Always build the committed sources with fresh Unity bundles. The export
// contains no local mod, credentials, saves, old binaries or QA captures.
export function verifiedKit(head: string, version: string) {
  ensureMac();
  const destination = join(store, head + "-" + version);
  if (!existsSync(destination)) {
    const scratch = mkdtempSync(join(store, ".building-"));
    try {
      const source = join(scratch, "source");
      const opened = join(scratch, "opened");
      const candidate = join(scratch, "candidate");
      for (const dir of [source, opened, candidate]) mkdirSync(dir);
      const tar = join(scratch, "commit.tar");
      // Omit design and presentation assets. Keep the menu icon references
      // and Grove CSV fixtures used by the packaged assembly tests.
      execFileSync("git", ["archive", "--format=tar", "-o", tar, head, "--", ".",
        ":(exclude)art", ":(exclude)image-templates", ":(exclude)release/workshop",
        ":(exclude)docs/assets/workshop", ":(exclude)docs/reference/assets/status-icons",
        ":(exclude)docs/reference/screenshots",
        ":(exclude)docs/research/grove/*.png", ":(exclude)docs/research/grove/*.jpg",
        ":(exclude)docs/research/grove/*.webp", ":(exclude)docs/research/grove/*.mp4"
      ], { cwd: root });
      execFileSync("tar", ["-xf", tar, "-C", source]);
      rmSync(tar);
      const env = { ...process.env, WILDFIRE_PLAYTEST_BUILD: version.split(".")[3],
        WILDFIRE_QA_PACKAGE: join(opened, "Wildfire") };
      function run(file: string, ...args: string[]) {
        ensureMac();
        execFileSync(process.execPath, ["scripts/" + file + ".ts", ...args], { cwd: source, stdio: "inherit", env });
      }
      run("package-release", "--version", version);
      // Deployment builds the whole solution. The package harness rebuilds
      // separately and replaces its references with the extracted DLLs.
      for (const project of ["src/Wildfire.Core", "src/Wildfire.Timberborn", "tests/Wildfire.Timberborn.Tests",
        "tests/Wildfire.Core.Tests", "tests/Wildfire.Shader.Tests"]) {
        for (const dir of ["bin", "obj"])
          rmSync(join(source, project, dir), { recursive: true, force: true });
      }
      // Keep the ZIP and its unpacked reference until package-playtest compares them.
      rmSync(join(source, "release/package/staging-mods"), { recursive: true });
      run("package-playtest");
      const output = join(source, "release/testers");
      const ids = readdirSync(output);
      if (ids.length !== 1) throw new Error("Expected one playtest ZIP");
      const assets = join(candidate, "assets");
      renameSync(join(output, ids[0]), assets);
      const passed = receipt(candidate, head, version);
      rmSync(join(source, "release/package"), { recursive: true });
      execFileSync("/usr/bin/unzip", ["-q", join(assets, passed.kit.zip), "-d", opened]);
      run("qa/packaged/assemblies");
      // Exclude both .NET projects. Unity still imports the local package
      // in Wildfire.Core/Combustion when it opens the bench project.
      rmSync(join(source, "src/Wildfire.Core/Wildfire.Core.csproj"));
      // Keep the data reference so the final bench can still verify every player file.
      const adapter = join(source, "src/Wildfire.Timberborn");
      for (const entry of readdirSync(adapter)) {
        if (entry !== "Data") rmSync(join(adapter, entry), { recursive: true });
      }
      run("qa/native/check");
      ensureMac();
      writeFileSync(passed.file, passed.data, { flag: "wx" });
      renameSync(candidate, destination);
    } finally {
      rmSync(scratch, { recursive: true, force: true });
    }
  }
  const verified = receipt(destination, head, version);
  if (readFileSync(verified.file, "utf8") !== verified.data) throw new Error("Verified playtest changed");
  console.log("Passed Mac package", verified.kit.directory);
  return verified.kit;
}
