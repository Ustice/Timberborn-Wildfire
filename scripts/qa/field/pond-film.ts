// bun scripts/qa/field/pond-film.ts <isolated fill drill> <isolated hold drill> <new folder>
import assert from "node:assert/strict";
import { mkdirSync, readFileSync } from "node:fs";
import { join, resolve } from "node:path";
import { filmInputs, label, run } from "./paired-film";

const [filled, held, output] = Bun.argv.slice(2).map(x => resolve(x));
const steps = Array.from({length:275}, (_,i) => i<100 ? (i+1)*4 : 400+(i-99)*16);

function inputs(dir: string, fill: boolean) {
  const mode = fill ? "fill" : "hold";
  const log = readFileSync(join(dir, "game.log"), "utf8");
  assert(log.includes("STAND done") && !log.includes("Exception:"));
  assert(log.includes("GROVE selected " + mode + "\n"));
  const deaths = [...log.matchAll(/^GROVE death (\d+) /gm)].map(m => Number(m[1]));
  const burning = new Map([...log.matchAll(/^STAND data False (\d+) \S+ (\d+) /gm)]
    .map(m => [Number(m[1]), Number(m[2])]));
  assert.equal(burning.size,800);
  const frames = steps.map(t => label(fill ? "Pond full" : "Pond dry", t, burning.get(t),
    deaths.filter(d => d<=t).length + " lost"));
  return filmInputs(dir,steps,frames,join(output,mode));
}

mkdirSync(output);
const crop = "crop=1080:810:340:104,scale=960:720:flags=lanczos,setsar=1";
const movie = join(output,"pond.mp4");
run(["ffmpeg","-nostdin","-v","error",...inputs(filled,true),...inputs(held,false),"-filter_complex",
  `[1:v]${crop}[a];[3:v]${crop}[b];[0:v][a][2:v][b]vstack=inputs=4,format=yuv420p`,
  "-c:v","libx264","-crf","18","-movflags","+faststart",movie]);
run(["ffmpeg","-nostdin","-v","error","-ss","14.5","-i",movie,
  "-frames:v","1","-q:v","2",join(output,"pond.jpg")]);
