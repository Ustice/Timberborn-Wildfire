import { copyFileSync, existsSync, mkdirSync, mkdtempSync, readFileSync, readdirSync, renameSync, rmSync, writeFileSync } from "node:fs";
import { join, resolve } from "node:path";
import { modFolderName, validateTimberbornModArtifact } from "./release-package-validation";
import { releaseManifestIdentity } from "./release-manifest";

const root = resolve(import.meta.dir, "..");

// Preserve the tested archive byte for byte. Only the outer filename changes.
export function preparePlaytest(packageDir: string, output: string) {
  const version = releaseManifestIdentity.Version;
  const original = join(packageDir, `Wildfire-${version}.zip`);
  mkdirSync(output, { recursive: true });
  const scratch = mkdtempSync(join(output, ".preparing-"));
  try {
    const archive = join(scratch, "candidate.zip");
    copyFileSync(original, archive);
    validateTimberbornModArtifact(join(packageDir, modFolderName), modFolderName, archive);

    const digest = new Bun.CryptoHasher("sha256").update(readFileSync(archive)).digest("hex");
    const id = digest.slice(0, 12);
    const filename = `Wildfire-${version}-macOS-${id}.zip`;
    const directory = join(output, id);
    renameSync(archive, join(scratch, filename));
    copyFileSync(join(root, "docs/release/playtest.txt"), join(scratch, "playtest.txt"));
    writeFileSync(join(scratch, "SHA256.txt"), `${digest}  ${filename}\n`);

    if (existsSync(directory)) {
      const entries = readdirSync(directory, { withFileTypes: true });
      const matches = entries.length === 3 && entries.every(entry =>
        entry.isFile() && existsSync(join(scratch, entry.name)) &&
        readFileSync(join(directory, entry.name)).equals(readFileSync(join(scratch, entry.name))));
      if (!matches) throw new Error("Existing playtest folder differs. Preserved " + directory);
    } else {
      renameSync(scratch, directory);
    }
    return { directory, filename, digest };
  } finally {
    rmSync(scratch, { recursive: true, force: true });
  }
}

if (import.meta.main) {
  const input = Bun.argv[2] ? resolve(Bun.argv[2]) : join(root, "release/package");
  const kit = preparePlaytest(input, join(root, "release/testers"));
  console.log("Private Mac playtest", kit.directory);
  console.log(kit.digest, kit.filename);
}
