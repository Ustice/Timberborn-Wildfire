import { existsSync, mkdtempSync, readFileSync, readdirSync, rmSync, statSync } from "node:fs";
import { tmpdir } from "node:os";
import { join, relative, resolve } from "node:path";
import { releaseManifestIdentity } from "./release-manifest.ts";

export type ReleaseManifest = {
  Id?: unknown;
  MinimumGameVersion?: unknown;
  Name?: unknown;
  Version?: unknown;
};

export type ValidatedReleaseManifest = {
  Id: string;
  MinimumGameVersion: string;
  Name: string;
  Version: string;
};

export type ArtifactSummary = {
  directory: string;
  fileCount: number;
  files: string[];
  manifest: ValidatedReleaseManifest;
  platformSupport: string;
  requiredBundles: string[];
  zipPath?: string;
};

export const modFolderName = "Wildfire";
export const workshopVersionFolderName = "version-1.0";

const repoRoot = resolve(import.meta.dir, "..");
const privateComputeShaderFolderName = "ComputeShaders";
const requiredAssemblies = ["Wildfire.Timberborn.dll", "Wildfire.Core.dll"];
const expectedManifest = releaseManifestIdentity satisfies ValidatedReleaseManifest;
const platformSupport = "macOS-only first release";
const requiredBundles = [
  "wildfire_compute_mac",
  "wildfire_diagnostic_mac",
  "wildfire_effects_mac",
  "wildfire_visual_mac",
];
const requiredBundleManifests = requiredBundles.map((name) => `${name}.manifest`);
const unsupportedPlatformBundlePattern =
  /(?:^|[/\\])ComputeShaders[/\\][^/\\]+_(?:win|windows|linux|steamos|steamdeck|deck|proton)(?:\.manifest)?$/u;
const blockedRootEntries = new Set([
  ".git",
  "artifacts",
  "docs",
  "kanban",
  "release",
  "src",
  "tests",
  "TestResults",
  "WildfireQA",
]);
const blockedFileExtensions = new Set([
  ".cs",
  ".csproj",
  ".pdb",
  ".timber",
  ".log",
  ".sln",
  ".slnx",
  ".ts",
  ".tsx",
]);

const fail = (message: string): never => {
  throw new Error(`[wildfire-release-validation] ${message}`);
};

const readJson = <T>(path: string): T => {
  try {
    return JSON.parse(readFileSync(path, "utf8")) as T;
  } catch (error) {
    return fail(`Could not parse JSON at ${path}: ${error instanceof Error ? error.message : String(error)}`);
  }
};

export const requireFile = (path: string): void => {
  if (!existsSync(path) || !statSync(path).isFile()) {
    fail(`Required release file is missing: ${path}`);
  }
};

export const requireDirectory = (path: string): void => {
  if (!existsSync(path) || !statSync(path).isDirectory()) {
    fail(`Required release directory is missing: ${path}`);
  }
};

const walkFiles = (root: string): string[] =>
  readdirSync(root, { withFileTypes: true }).flatMap((entry) => {
    const path = join(root, entry.name);
    if (entry.isDirectory()) {
      return walkFiles(path);
    }

    if (!entry.isFile()) fail(`Unsupported release entry: ${path}`);
    return [path];
  });

export const validateManifest = (artifactDir: string): ValidatedReleaseManifest => {
  const manifestPath = join(artifactDir, "manifest.json");
  requireFile(manifestPath);
  const manifest = readJson<ReleaseManifest>(manifestPath);
  const requiredKeys = ["Id", "MinimumGameVersion", "Name", "Version"] as const;

  requiredKeys
    .filter((key) => typeof manifest[key] !== "string" || !manifest[key].trim())
    .forEach((key) => fail(`manifest.json must contain a non-empty string ${key}.`));

  if (!/^\d+\.\d+\.\d+\.\d+$/u.test(manifest.Version as string)) {
    fail(`manifest.json Version must use four numeric components: ${String(manifest.Version)}`);
  }

  Object.entries(expectedManifest)
    .filter(([key, value]) => manifest[key as keyof ReleaseManifest] !== value)
    .forEach(([key, value]) => fail(`manifest.json ${key} must be ${value} for the first release package.`));

  return {
    Id: manifest.Id as string,
    MinimumGameVersion: manifest.MinimumGameVersion as string,
    Name: manifest.Name as string,
    Version: manifest.Version as string,
  };
};

const validateRequiredFiles = (artifactDir: string): void => {
  requireDirectory(join(artifactDir, "Scripts"));
  requireDirectory(join(artifactDir, privateComputeShaderFolderName));

  [
    ...requiredAssemblies.map((name) => join(artifactDir, "Scripts", name)),
    ...requiredBundles.map((name) => join(artifactDir, privateComputeShaderFolderName, name)),
    ...requiredBundleManifests.map((name) => join(artifactDir, privateComputeShaderFolderName, name)),
  ].forEach(requireFile);

  for (const name of requiredAssemblies) {
    if (readFileSync(join(artifactDir, "Scripts", name)).includes(repoRoot)) {
      fail(`Release assembly contains a local build path: ${name}`);
    }
  }
};

const validatePlatformLayout = (files: string[]): void => {
  const blockedPlatformArtifacts = files.filter((path) => unsupportedPlatformBundlePattern.test(path));
  if (blockedPlatformArtifacts.length > 0) {
    fail(
      [
        `Release artifact contains unsupported or unvalidated platform bundles for ${platformSupport}:`,
        blockedPlatformArtifacts.join(", "),
      ].join(" "),
    );
  }
};

const validateModData = (artifactDir: string, files: string[]): void => {
  const sourceDataDir = join(repoRoot, "src", "Wildfire.Timberborn", "Data");
  if (!existsSync(sourceDataDir)) {
    return;
  }

  const expected = new Set([
    "manifest.json",
    ...requiredAssemblies.map((name) => join("Scripts", name)),
    ...[...requiredBundles, ...requiredBundleManifests].map((name) => join(privateComputeShaderFolderName, name)),
  ]);
  for (const sourcePath of walkFiles(sourceDataDir)) {
    const name = relative(sourceDataDir, sourcePath);
    expected.add(name);
    const packagedPath = join(artifactDir, name);
    requireFile(packagedPath);
    if (!readFileSync(sourcePath).equals(readFileSync(packagedPath))) {
      fail(`Packaged Timberborn data differs from source: ${packagedPath}`);
    }
  }

  // A local screenshot, report or save extract can have a perfectly ordinary data extension.
  const extra = files.filter((path) => !expected.has(path));
  if (extra.length) fail(`Unexpected player files: ${extra.join(", ")}`);
};

const validateExclusions = (artifactDir: string, files: string[]): void => {
  const blockedEntries = files
    .map((path) => relative(artifactDir, path))
    .filter((path) => {
      const segments = path.split(/[\\/]/u);
      const extension = path.slice(path.lastIndexOf("."));

      if (segments[0] === "Scripts") return segments.length !== 2 || !requiredAssemblies.includes(segments[1]);
      return segments.some((segment) => blockedRootEntries.has(segment)) || blockedFileExtensions.has(extension.toLowerCase());
    });

  if (blockedEntries.length > 0) {
    fail(`Release artifact contains blocked files: ${blockedEntries.join(", ")}`);
  }
};

const validateBundleManifestText = (artifactDir: string): void => {
  requiredBundleManifests
    .map((name) => join(artifactDir, privateComputeShaderFolderName, name))
    .forEach((path) => {
      const text = readFileSync(path, "utf8");
      if (!text.includes("Assets/WildfireGenerated/")) {
        fail(`AssetBundle manifest does not describe generated Wildfire assets: ${path}`);
      }
    });
};

// With Bun 1.3.8 on macOS a fast unzip process can leave a pipe empty on
// exit 0. Use a distinct scratch file for each read, never an archive path.
function readZip(zipPath: string, output: string, entry?: string) {
  const args = entry ? ["-p", zipPath, entry.replace(/[?*\[]/gu, "\\$&")] : ["-Z1", zipPath];
  const result = Bun.spawnSync(["unzip", ...args], {
    cwd: repoRoot,
    stdout: Bun.file(output),
    stderr: "pipe",
  });
  if (result.exitCode !== 0) fail(`Could not inspect release zip ${zipPath}: ${result.stderr.toString()}`);
  return readFileSync(output);
}

function validateZipEntries(entries: string[], required: string[]) {
  const blocked = entries.filter((entry) => entry.startsWith("__MACOSX/") || entry.includes("/._"));
  if (blocked.length > 0) fail(`Release zip contains macOS resource-fork entries: ${blocked.join(", ")}`);
  validatePlatformLayout(entries);
  const missing = new Set(required);
  for (const entry of entries) {
    if (entry.endsWith("/")) continue;
    if (!missing.delete(entry)) fail(`Unexpected or duplicate release zip entry: ${entry}`);
  }
  for (const entry of missing) fail(`Release zip is missing ${entry}`);
}

function validateZip(zipPath: string, artifactDir: string, artifactName: string, files: string[]) {
  requireFile(zipPath);
  const dir = mkdtempSync(join(tmpdir(), "wildfire-zip-"));
  try {
    const listing = readZip(zipPath, join(dir, "entries"));
    const required = files.map((path) => `${artifactName}/${path.replaceAll("\\", "/")}`);
    validateZipEntries(listing.toString("utf8").split(/\r?\n/u).filter(Boolean), required);

    // A previous build can have the same version and all the right names.
    // Compare each member separately so unzip also checks its CRC.
    for (const [i, entry] of required.entries()) {
      const bytes = readZip(zipPath, join(dir, String(i)), entry);
      if (!bytes.equals(readFileSync(join(artifactDir, files[i])))) fail(`Release zip differs from staged file: ${entry}`);
    }
  } finally {
    rmSync(dir, { force: true, recursive: true });
  }
}

export const validateTimberbornModArtifact = (
  artifactDir: string,
  artifactName: string,
  zipPath?: string,
): ArtifactSummary => {
  requireDirectory(artifactDir);
  const manifest = validateManifest(artifactDir);
  validateRequiredFiles(artifactDir);
  validateBundleManifestText(artifactDir);

  const files = walkFiles(artifactDir).map((path) => relative(artifactDir, path)).sort();
  validateExclusions(artifactDir, files.map((path) => join(artifactDir, path)));
  validatePlatformLayout(files);
  validateModData(artifactDir, files);

  if (zipPath) {
    validateZip(zipPath, artifactDir, artifactName, files);
  }

  return {
    directory: artifactDir,
    fileCount: files.length,
    files,
    manifest,
    platformSupport,
    requiredBundles,
    zipPath,
  };
};
