import { workshopDraft } from "./workshop-draft";
import { existsSync, statSync } from "node:fs";
import { mkdir, readFile, writeFile } from "node:fs/promises";
import { dirname, isAbsolute, resolve } from "node:path";
import { spawnSync } from "node:child_process";
import {
  validateTimberbornModArtifact,
  workshopVersionFolderName,
} from "./release-package-validation.ts";

type Options = {
  dryRun: boolean;
  skipPreview: boolean;
  publishedFileId?: string;
  user?: string;
  vdfPath: string;
  sourceImagePath: string;
  previewImagePath: string;
  contentFolderPath: string;
};

const root = resolve(import.meta.dir, "..");

const usage = `Usage: bun scripts/publish-steam-workshop.ts [options]

Options:
  --user <account>       Steam account name. Defaults to STEAM_USER.
  --published-file-id <id>
                         Check the reviewed item id or set the draft id. Defaults to STEAM_WORKSHOP_PUBLISHED_FILE_ID.
  --vdf <path>           Workshop item VDF. Default: release/workshop/wildfire-workshop-item.vdf
  --content-folder <path>
                         Workshop content folder. Default: release/workshop/content.
  --source <path>        Tracked thumbnail source image. Default: release/workshop/wildfire-workshop-thumbnail.png
  --preview <path>       Generated preview image. Default: release/workshop/wildfire-workshop-thumbnail.jpg
  --skip-preview         Do not regenerate the preview image.
  --dry-run              Validate locally. Draft a private listing when no VDF exists. No account needed.
  --help                 Show this help.

STEAM_PASSWORD is optional. If omitted, SteamCMD prompts for the password and Steam Guard code.`;

function parseArgs(argv: string[]): Options {
  const options: Options = {
    dryRun: false,
    skipPreview: false,
    publishedFileId: process.env.STEAM_WORKSHOP_PUBLISHED_FILE_ID,
    user: process.env.STEAM_USER,
    vdfPath: "release/workshop/wildfire-workshop-item.vdf",
    contentFolderPath: "release/workshop/content",
    sourceImagePath: "release/workshop/wildfire-workshop-thumbnail.png",
    previewImagePath: "release/workshop/wildfire-workshop-thumbnail.jpg",
  };

  argv.reduce((skipNext, arg, index) => {
    if (skipNext) {
      return false;
    }

    const readValue = (name: string): string => {
      const value = argv[index + 1];
      if (!value || value.startsWith("--")) {
        throw new Error(`${name} requires a value.`);
      }
      return value;
    };

    switch (arg) {
      case "--help":
        console.log(usage);
        process.exit(0);
      case "--dry-run":
        options.dryRun = true;
        return false;
      case "--skip-preview":
        options.skipPreview = true;
        return false;
      case "--user":
        options.user = readValue(arg);
        return true;
      case "--published-file-id":
        options.publishedFileId = readValue(arg);
        return true;
      case "--vdf":
        options.vdfPath = readValue(arg);
        return true;
      case "--content-folder":
        options.contentFolderPath = readValue(arg);
        return true;
      case "--source":
        options.sourceImagePath = readValue(arg);
        return true;
      case "--preview":
        options.previewImagePath = readValue(arg);
        return true;
      default:
        throw new Error(`Unknown argument: ${arg}`);
    }
  }, false);

  return options;
}

function absolutePath(path: string): string {
  return isAbsolute(path) ? path : resolve(root, path);
}

function requireFile(path: string, label: string): void {
  if (!existsSync(path) || !statSync(path).isFile()) {
    throw new Error(`${label} does not exist or is not a file: ${path}`);
  }
}

function requireDirectory(path: string, label: string): void {
  if (!existsSync(path) || !statSync(path).isDirectory()) {
    throw new Error(`${label} does not exist or is not a directory: ${path}`);
  }
}

function runCommand(command: string, args: string[]): void {
  const result = spawnSync(command, args, {
    cwd: root,
    stdio: "inherit",
    env: process.env,
  });

  if (result.error) {
    throw result.error;
  }

  if (result.status !== 0) {
    throw new Error(`${command} exited with status ${result.status ?? "unknown"}.`);
  }
}

function parseVdfValue(vdf: string, key: string): string | undefined {
  const matches = [...vdf.matchAll(new RegExp(`"${key}"\\s+"([^"]*)"`, "gi"))];
  if (matches.length > 1) throw new Error("Repeated VDF key " + key);
  return matches[0]?.[1];
}

async function main(): Promise<void> {
  const options = parseArgs(process.argv.slice(2));
  const vdfPath = absolutePath(options.vdfPath);
  const contentFolderPath = absolutePath(options.contentFolderPath);
  const sourceImagePath = absolutePath(options.sourceImagePath);
  const previewImagePath = absolutePath(options.previewImagePath);
  const reviewed = existsSync(vdfPath);
  if (!reviewed && !options.dryRun)
    throw new Error("Missing reviewed Workshop VDF. Use --dry-run to generate a draft first.");

  requireFile(sourceImagePath, "Cover source image");

  if (!options.skipPreview && !options.dryRun) {
    await mkdir(dirname(previewImagePath), { recursive: true });
    runCommand(
      "magick",
      [
        sourceImagePath,
        "-resize",
        "1920x1080^",
        "-gravity",
        "center",
        "-extent",
        "1920x1080",
        "-strip",
        "-quality",
        "82",
        previewImagePath,
      ],
    );
  }

  requireFile(previewImagePath, "Workshop preview image");
  const previewSizeLimitBytes = 1_000_000;
  const previewSizeBytes = statSync(previewImagePath).size;

  if (previewSizeBytes >= previewSizeLimitBytes) {
    throw new Error(
      `Workshop preview image is ${previewSizeBytes} bytes; Steam requires less than ${previewSizeLimitBytes} bytes.`,
    );
  }

  const vdf = reviewed
    ? await readFile(vdfPath, "utf8")
    : workshopDraft(await readFile(resolve(root, "docs/release/workshop-listing.md"), "utf8"),
      options.publishedFileId ?? "0", contentFolderPath, previewImagePath);
  const contentFolder = parseVdfValue(vdf, "contentfolder");
  const publishedFileId = parseVdfValue(vdf, "publishedfileid");

  if (!/^[0-3]$/.test(parseVdfValue(vdf, "visibility") ?? "")) throw new Error("Missing or invalid Workshop visibility.");
  if (parseVdfValue(vdf, "appid") !== "1062090") throw new Error("Expected a Timberborn Workshop VDF.");
  if (options.publishedFileId && options.publishedFileId !== publishedFileId)
    throw new Error("Workshop item id conflicts with the reviewed VDF.");
  if (!contentFolder || !publishedFileId || !/^\d+$/.test(publishedFileId) || !parseVdfValue(vdf, "previewfile")) {
    throw new Error("Workshop VDF must include contentfolder, previewfile, and publishedfileid.");
  }

  requireDirectory(contentFolder, "VDF contentfolder");
  validateTimberbornModArtifact(resolve(contentFolder, workshopVersionFolderName), workshopVersionFolderName);

  const generatedVdfPath = resolve(root, "release/workshop/wildfire-workshop-item.generated.vdf");
  if (generatedVdfPath === vdfPath) throw new Error("Keep the reviewed VDF separate from generated output.");
  const generatedVdf = vdf.replace(/"previewfile"\s+"[^"]*"/i, () => `"previewfile"\t\t"${previewImagePath}"`);
  await writeFile(generatedVdfPath, generatedVdf);

  // Never echo login arguments, including on a dry run.
  const build = ["+workshop_build_item", generatedVdfPath, "+quit"];
  const display = ["+login", "<account>", ...build];
  await writeFile(resolve(root, "release/workshop/last-publish-command.txt"), "steamcmd " + display.join(" ") + "\n");
  if (!reviewed) console.log("Private draft only. Review the target, visibility and copy before use.");
  console.log(`${options.dryRun ? "Checking" : "Publishing"} Workshop item ${publishedFileId} from ${contentFolder}`);
  console.log("steamcmd " + display.join(" "));
  if (options.dryRun) return;
  if (!options.user) throw new Error("Missing Steam account. Pass --user or set STEAM_USER.");
  const password = process.env.STEAM_PASSWORD;
  const args = ["+login", options.user, ...(password ? [password] : []), ...build];
  runCommand("steamcmd", args);
}

main().catch((error: unknown) => {
  console.error(error instanceof Error ? error.message : error);
  process.exitCode = 1;
});
