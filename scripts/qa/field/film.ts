// bun scripts/qa/field/film.ts <one tile> <two tiles> <new output directory>
// Native screenshots only. Labels below come from the same exchange as each image.
import { readFileSync } from "node:fs";
import { label, pairedFilm } from "./paired-film";
import { join, resolve } from "node:path";
import assert from "node:assert/strict";

const [low, high, output] = Bun.argv.slice(2).map(value => resolve(value));
const ticks = [
  ...Array.from({ length: 151 }, (_, n) => 680 + n * 4),
  ...Array.from({ length: 111 }, (_, n) => 2000 + n * 8),
];

function inspect(dir: string, height: number) {
  const log = readFileSync(join(dir, "game.log"), "utf8");
  assert(log.includes("STAND done") && !log.includes("Exception:"));
  assert(log.includes(`GROVE crew Runners height=${height}`));
  const pours = [...log.matchAll(/^GROVE bucket (\d+) \d+$/gm)].map(match => Number(match[1]));
  assert.deepEqual(pours, [844, 848, 852, 1016, 1020, 1024]);
  const deaths = [...log.matchAll(/^GROVE death (\d+) /gm)].map(match => Number(match[1]));
  const burning = new Map([...log.matchAll(/^STAND data True (\d+) \S+ (\d+) /gm)]
    .map(match => [Number(match[1]), Number(match[2])]));
  assert.equal(burning.size, 800);
  const wet = new Map<number, number>();
  for (const line of readFileSync(join(dir, "trees.csv"), "utf8").trim().split("\n").slice(1)) {
    const [step, tile, depth] = line.split(",").map(Number);
    if (tile % 16 !== 7 && depth > 0) wet.set(step, (wet.get(step) ?? 0) + 1);
  }
  return ticks.map(step => {
    const lost = deaths.filter(t => t <= step).length;
    const title = height === 1 ? "Low walls" : "High walls";
    const caption = step < 2000 ? `${wet.get(step) ?? 0} wet outside` : `${lost} lost`;
    return label(title,step,burning.get(step),caption);
  });
}

pairedFilm([low, high], ticks, [inspect(low, 1), inspect(high, 2)], output, "walls");
