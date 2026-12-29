import { readdirSync } from "node:fs";
import { join } from "node:path";
import { modFolderName, requireDirectory, validateTimberbornModArtifact, workshopVersionFolderName } from "./release-package-validation";

// Steam distributes the whole contentfolder. The current Mac playtest ships
// one version directory, while the matching ZIP uses the Wildfire/ prefix.
export function validateWorkshopContent(root: string, zipPath?: string) {
  requireDirectory(root);
  const entries = readdirSync(root, { withFileTypes: true });
  if (entries.length !== 1 || !entries[0].isDirectory() || entries[0].name !== workshopVersionFolderName)
    throw new Error(`Expected only the Workshop version folder ${workshopVersionFolderName} in ${root}`);
  return validateTimberbornModArtifact(join(root, workshopVersionFolderName), modFolderName, zipPath);
}
