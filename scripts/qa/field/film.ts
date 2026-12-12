// bun scripts/qa/field/film.ts <one tile> <two tiles> <new output directory>
// Native screenshots only. Labels below come from the same exchange as each image.
import { mkdirSync, readFileSync, symlinkSync } from "node:fs";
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
    const file = join(dir, `film-${String(step).padStart(4, "0")}.png`);
    const bytes = readFileSync(file);
    assert.equal(bytes.readUInt32BE(16), 1920);
    assert.equal(bytes.readUInt32BE(20), 1080);
    const lost = deaths.filter(t => t <= step).length;
    const title = height === 1 ? "Low walls" : "High walls";
    const caption = step < 2000 ? `${wet.get(step) ?? 0} wet outside` : `${lost} lost`;
    const svg = `<svg xmlns="http://www.w3.org/2000/svg" width="960" height="74">
      <rect width="960" height="74" fill="#0b151b"/>
      <g font-family="Arial" font-size="33" fill="#e3edef">
        <text x="20" y="48" font-weight="bold">${title}</text>
        <text x="242" y="48" fill="#addbff">${(step * .15).toFixed(1)} s</text>
        <text x="455" y="48" fill="#ffbd69">${burning.get(step)} burning</text>
        <text x="940" y="48" text-anchor="end" fill="#94dacc">${caption}</text>
      </g></svg>`;
    return { file, svg };
  });
}

function run(cmd: string[], stdin?: Uint8Array) {
  const result = Bun.spawnSync({ cmd, stdin, stdout: "inherit", stderr: "inherit" });
  assert(result.success, cmd[0] + " failed");
}

const rows = [inspect(low, 1), inspect(high, 2)];
mkdirSync(output);
const inputs = [];
for (const [row, frames] of rows.entries()) {
  const folder = join(output, String(row));
  mkdirSync(folder);
  for (const [i, { file, svg }] of frames.entries()) {
    symlinkSync(file, join(folder, `native-${i}.png`));
    run(["rsvg-convert", "-o", join(folder, `label-${i}.png`)], Buffer.from(svg));
  }
  for (const part of ["label", "native"]) {
    inputs.push("-framerate", "12", "-i", join(folder, part + "-%d.png"));
  }
}
const crop = "crop=1200:750:340:112,scale=960:600:flags=lanczos,setsar=1";
run(["ffmpeg", "-nostdin", "-v", "error", ...inputs, "-filter_complex",
  `[1:v]${crop}[a];[3:v]${crop}[b];[0:v][a][2:v][b]vstack=inputs=4,format=yuv420p`,
  "-c:v", "libx264", "-crf", "18", "-movflags", "+faststart", join(output, "walls.mp4")]);
