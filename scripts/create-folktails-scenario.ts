#!/usr/bin/env bun
import { copyFileSync, constants, mkdirSync } from "node:fs";
import { dirname } from "node:path";
import { createFolktailsWorld, generateResponseScenario } from "./create-warden-scenario";

const [source, output, install] = process.argv.slice(2);
if (!source || !output) throw new Error("Usage: bun scripts/create-folktails-scenario.ts SOURCE.timber OUTPUT.timber [NEW-INSTALL-PATH.timber]");
const result = generateResponseScenario(source, output, createFolktailsWorld);
if (install) { mkdirSync(dirname(install), { recursive: true }); copyFileSync(output, install, constants.COPYFILE_EXCL); }
console.log(JSON.stringify(result, null, 2));
