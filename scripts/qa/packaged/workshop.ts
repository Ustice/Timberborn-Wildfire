import { cpSync, mkdirSync, readdirSync } from "node:fs";
import { join } from "node:path";
import { modFolderName, validateTimberbornModArtifact, workshopVersionFolderName } from "../../release-package-validation";

// For a single-version playtest. Steam distributes the entire content folder.
// The ZIP keeps its Wildfire/ prefix even though Steam uses version-1.0/.
export function checkWorkshop(root: string, zip: string) {
  const entries = readdirSync(root, { withFileTypes: true });
  if (entries.length !== 1 || !entries[0].isDirectory() || entries[0].name !== workshopVersionFolderName)
    throw new Error("Expected only the Workshop version folder in this playtest");
  return validateTimberbornModArtifact(join(root, workshopVersionFolderName), modFolderName, zip);
}

export function stageWorkshop(root: string, zip: string, extracted: string) {
  validateTimberbornModArtifact(extracted, modFolderName, zip);
  mkdirSync(root);
  cpSync(extracted, join(root, workshopVersionFolderName), { recursive: true, force: false, errorOnExist: true });
  return checkWorkshop(root, zip);
}

if (import.meta.main) {
  const [root, zip, extracted, ...extra] = Bun.argv.slice(2);
  if (!Bun.env.WILDFIRE_PLAYTEST_BUILD || !root || !zip || extra.length)
    throw new Error("Set WILDFIRE_PLAYTEST_BUILD and supply CONTENT_ROOT ZIP [EXTRACTED_WILDFIRE]");
  const result = extracted ? stageWorkshop(root, zip, extracted) : checkWorkshop(root, zip);
  console.log("Workshop files match the ZIP", result.manifest.Version, result.fileCount);
}
