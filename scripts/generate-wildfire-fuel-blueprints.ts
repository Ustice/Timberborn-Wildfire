#!/usr/bin/env bun

import {
  existsSync,
  mkdirSync,
  readFileSync,
  rmSync,
  writeFileSync,
} from "fs";
import { dirname, join, resolve } from "path";
import { defaultCatalogPath, readCatalog, type CatalogRow, type CatalogType } from "./fuel-catalog";

type GeneratedBlueprint = {
  relativePath: string;
  content: string;
};

type Options = {
  catalogPath: string;
  check: boolean;
  outputRoot: string;
};

const repoRoot = resolve(import.meta.dir, "..");
const defaultOutputRoot = join(repoRoot, "src", "Wildfire.Timberborn", "Blueprints");
const specNameByType: Record<CatalogType, string> = {
  good: "WildfireFuelSpec",
  tree: "WildfireBurnableSpec",
  crop: "WildfireBurnableSpec",
  bush: "WildfireBurnableSpec",
  building: "WildfireBurnableSpec",
};

const parseArgs = (args: string[]): Options => {
  const options: Options = {
    catalogPath: defaultCatalogPath,
    check: false,
    outputRoot: defaultOutputRoot,
  };

  for (let index = 0; index < args.length; index += 1) {
    const arg = args[index] ?? "";

    if (arg === "--catalog") {
      options.catalogPath = resolve(requireValue(args, ++index, arg));
    } else if (arg.startsWith("--catalog=")) {
      options.catalogPath = resolve(arg.slice("--catalog=".length));
    } else if (arg === "--check") {
      options.check = true;
    } else if (arg === "--output") {
      options.outputRoot = resolve(requireValue(args, ++index, arg));
    } else if (arg.startsWith("--output=")) {
      options.outputRoot = resolve(arg.slice("--output=".length));
    } else {
      throw new Error(`Unknown argument: ${arg}`);
    }
  }

  return options;
};

const requireValue = (args: string[], index: number, flag: string): string => {
  const value = args[index];
  if (!value || value.startsWith("--")) {
    throw new Error(`${flag} requires a value.`);
  }

  return value;
};

const generateBlueprints = (rows: CatalogRow[]): GeneratedBlueprint[] =>
  rows.map((row) => ({
    relativePath: row.path,
    content: `${JSON.stringify(
      {
        [specNameByType[row.type]]: {
          Type: row.type,
          Fuel: row.fuel,
          "Destruction Threshold": row.destructionThreshold,
          Flammability: row.flammability,
          Explosive: row.explosive,
          Contaminated: row.contaminated,
        },
      },
      null,
      2,
    )}\n`,
  }));

const writeBlueprints = (outputRoot: string, blueprints: GeneratedBlueprint[], check: boolean): void => {
  if (check) {
    const mismatches = blueprints
      .map((blueprint) => [join(outputRoot, blueprint.relativePath), blueprint.content] as const)
      .filter(([path, content]) => !existsSync(path) || readFileSync(path, "utf8") !== content)
      .map(([path]) => path);

    if (mismatches.length > 0) {
      throw new Error(`Generated blueprints are out of date:\n${mismatches.join("\n")}`);
    }

    return;
  }

  if (existsSync(outputRoot)) {
    rmSync(outputRoot, { recursive: true, force: true });
  }

  blueprints.forEach((blueprint) => {
    const path = join(outputRoot, blueprint.relativePath);
    mkdirSync(dirname(path), { recursive: true });
    writeFileSync(path, blueprint.content);
  });
};

const main = (): void => {
  const options = parseArgs(Bun.argv.slice(2));
  const rows = readCatalog(options.catalogPath);
  const blueprints = generateBlueprints(rows);
  writeBlueprints(options.outputRoot, blueprints, options.check);

  const counts = rows.reduce<Record<string, number>>(
    (accumulator, row) => ({
      ...accumulator,
      [row.type]: (accumulator[row.type] ?? 0) + 1,
    }),
    {},
  );

  console.log(
    `[wildfire-blueprints] ${options.check ? "checked" : "generated"} ` +
      `${blueprints.length} blueprints ` +
      Object.entries(counts)
        .map(([type, count]) => `${type}=${count}`)
        .join(" "),
  );
};

main();
