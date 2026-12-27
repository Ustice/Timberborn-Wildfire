import { existsSync, readFileSync } from "fs";
import { join } from "path";

export type CatalogType = "good" | "tree" | "crop" | "bush" | "building";

export type CatalogRow = {
  id: string;
  type: CatalogType;
  path: string;
  fuel: number;
  destructionThreshold: number;
  flammability: number;
  explosive: boolean;
  contaminated: boolean;
};

export const defaultCatalogPath = join(import.meta.dir, "..", "wildfire-fuel-catalog.csv");
const requiredHeaders = [
  "Id",
  "Type",
  "Path",
  "Fuel",
  "Destruction Threshold",
  "Flammability",
  "Explosive",
  "Contaminated",
];
const parseCsv = (text: string): string[][] => {
  const rows: string[][] = [];
  let row: string[] = [];
  let field = "";
  let quoted = false;

  Array.from(text.replace(/^\uFEFF/u, "")).forEach((character, index, characters) => {
    if (quoted) {
      if (character === "\"" && characters[index + 1] === "\"") {
        field += "\"";
        characters[index + 1] = "";
      } else if (character === "\"") {
        quoted = false;
      } else if (character !== "") {
        field += character;
      }

      return;
    }

    if (character === "\"") {
      quoted = true;
    } else if (character === ",") {
      row.push(field);
      field = "";
    } else if (character === "\n") {
      row.push(field.replace(/\r$/u, ""));
      field = "";
      if (row.some((value) => value.length > 0)) {
        rows.push(row);
      }
      row = [];
    } else {
      field += character;
    }
  });

  if (field.length > 0 || row.length > 0) {
    row.push(field.replace(/\r$/u, ""));
    rows.push(row);
  }

  return rows;
};

export const readCatalog = (catalogPath = defaultCatalogPath): CatalogRow[] => {
  if (!existsSync(catalogPath)) {
    throw new Error(`Fuel catalog CSV is missing: ${catalogPath}`);
  }

  const rows = parseCsv(readFileSync(catalogPath, "utf8"));
  const headers = rows[0] ?? [];
  const missingHeaders = requiredHeaders.filter((header) => !headers.includes(header));
  if (missingHeaders.length > 0) {
    throw new Error(`Fuel catalog is missing required headers: ${missingHeaders.join(", ")}`);
  }

  return rows
    .slice(1)
    .map((row, rowIndex) => parseCatalogRow(headers, row, rowIndex + 2))
    .sort((left, right) => left.path.localeCompare(right.path));
};

const parseCatalogRow = (headers: string[], row: string[], rowNumber: number): CatalogRow => {
  const value = (header: string): string => row[headers.indexOf(header)]?.trim() ?? "";
  const type = value("Type").toLowerCase();
  if (!isCatalogType(type)) {
    throw new Error(`Invalid Type at row ${rowNumber}: ${value("Type")}`);
  }

  const path = value("Path");
  if (!path.endsWith(".blueprint.json")) {
    throw new Error(`Invalid Path at row ${rowNumber}: ${path}`);
  }

  return {
    id: requireCell(value("Id"), "Id", rowNumber),
    type,
    path,
    fuel: parseNumberCell(value("Fuel"), "Fuel", rowNumber),
    destructionThreshold: parseNumberCell(value("Destruction Threshold"), "Destruction Threshold", rowNumber),
    flammability: parseNumberCell(value("Flammability"), "Flammability", rowNumber),
    explosive: parseBooleanCell(value("Explosive"), "Explosive", rowNumber),
    contaminated: parseBooleanCell(value("Contaminated"), "Contaminated", rowNumber),
  };
};

const isCatalogType = (value: string): value is CatalogType =>
  value === "good" || value === "tree" || value === "crop" || value === "bush" || value === "building";

const requireCell = (value: string, header: string, rowNumber: number): string => {
  if (value.length === 0) {
    throw new Error(`Missing ${header} at row ${rowNumber}.`);
  }

  return value;
};

const parseNumberCell = (value: string, header: string, rowNumber: number): number => {
  if (value.length === 0) {
    return 0;
  }

  const parsed = Number(value);
  if (!Number.isFinite(parsed)) {
    throw new Error(`Invalid ${header} at row ${rowNumber}: ${value}`);
  }

  return parsed;
};

const parseBooleanCell = (value: string, header: string, rowNumber: number): boolean => {
  if (/^true$/iu.test(value)) {
    return true;
  }

  if (/^false$/iu.test(value) || value.length === 0) {
    return false;
  }

  throw new Error(`Invalid ${header} at row ${rowNumber}: ${value}`);
};
