// bun scripts/qa/field/ridge-film.ts <upper pine> <lower pine> <new output directory>
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { join, resolve } from "node:path";
import { label, pairedFilm } from "./paired-film";

const [upper, lower, output] = Bun.argv.slice(2).map(value => resolve(value));
const ticks = Array.from({ length: 200 }, (_, n) => 48 + n * 8);

function inspect(dir: string, seed: 21 | 22) {
  const log = readFileSync(join(dir, "game.log"), "utf8");
  assert(log.includes("STAND done") && !log.includes("Exception:"));
  assert(log.includes(`GROVE ignition tile ${seed}\n`));
  assert(log.includes("GROVE heights "));
  const deaths = [...log.matchAll(/^GROVE death (\d+) /gm)].map(match => Number(match[1]));
  const burning = new Map([...log.matchAll(/^STAND data False (\d+) \S+ (\d+) /gm)]
    .map(match => [Number(match[1]), Number(match[2])]));
  assert.equal(burning.size, 800);
  const title = seed === 21 ? "Upper pine" : "Lower pine";
  return ticks.map(step => label(title, step, burning.get(step), `${deaths.filter(t => t <= step).length} lost`));
}

pairedFilm([upper, lower], ticks, [inspect(upper, 21), inspect(lower, 22)], output, "ridge");
