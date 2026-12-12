// bun scripts/qa/field/forest-film.ts <validated full forest trial> <new output directory>
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { join, resolve } from "node:path";
import { filmInputs, label, run } from "./paired-film";

const [dir,output] = Bun.argv.slice(2).map(value => resolve(value));
const log = readFileSync(join(dir, "game.log"), "utf8");
assert(log.includes("STAND done") && !log.includes("Exception:"));
assert(log.includes("GROVE ignition tile 110\n") && /^GROVE (mesh \d+ vertices|cards \d+ bytes) for 140 trees$/m.test(log));
const deaths = [...log.matchAll(/^GROVE death (\d+) /gm)].map(m => Number(m[1]));
const burning = new Map([...log.matchAll(/^STAND data False (\d+) \S+ (\d+) /gm)]
  .map(m => [Number(m[1]), Number(m[2])]));
assert.equal(burning.size,800);
assert.equal(deaths.length,48);
const steps = Array.from({length:200}, (_,i) => (i+1)*16);
const frames = steps.map(t => label("140 pines",t,burning.get(t),`${deaths.filter(d => d<=t).length} lost`));
const inputs = filmInputs(dir, steps, frames, output);
run(["ffmpeg","-nostdin","-v","error",...inputs,"-filter_complex",
  "[1:v]crop=1280:864:350:130,scale=960:648:flags=lanczos,setsar=1[a];[0:v][a]vstack,format=yuv420p",
  "-c:v","libx264","-crf","18","-movflags","+faststart",join(output,"beyond.mp4")]);
run(["ffmpeg","-nostdin","-v","error","-ss","7.25","-i",join(output,"beyond.mp4"),
  "-frames:v","1","-q:v","2",join(output,"beyond.jpg")]);
