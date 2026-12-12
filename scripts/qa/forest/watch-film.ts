// Encode a reviewed in-game run. Unity captures only the game framebuffer.
import assert from "node:assert/strict";
import { existsSync, mkdirSync, readFileSync, symlinkSync } from "node:fs";
import { join, resolve } from "node:path";
import { run } from "../field/paired-film";
import { dispatched } from "./drill";

const [source, output] = Bun.argv.slice(2).map(file => resolve(file));
const log = readFileSync(join(source, "game.log"), "utf8");
assert(existsSync(join(source, "watch-film")) && existsSync(join(source, "completed-lock/lock.json")));
assert(log.includes("STAND done") && !/Exception:|Shader error/.test(log) && dispatched(log, true));
run(["python3", "-B", join(import.meta.dir, "../field/worker_paths.py"), source]);
const frames = Array.from({ length: 200 }, (_, i) => {
  const file = join(source, "film-" + String((i+1)*4).padStart(4, "0") + ".png");
  const bytes = readFileSync(file);
  assert.equal(bytes.readUInt32BE(16), 1920);
  assert.equal(bytes.readUInt32BE(20), 1080);
  return file;
});
mkdirSync(output);
frames.forEach((file, i) => symlinkSync(file, join(output, i + ".png")));
const movie = join(output, "watch.mp4");
run(["ffmpeg", "-nostdin", "-v", "error", "-framerate", "10", "-i", join(output, "%d.png"),
  "-vf", "scale=1440:810:flags=lanczos,format=yuv420p", "-c:v", "libx264", "-crf", "18",
  "-movflags", "+faststart", movie]);
const pour = Number(log.match(/^RUNNER poured (\d+)/m)?.[1]);
run(["ffmpeg", "-nostdin", "-v", "error", "-ss", String((pour/4-5)/10), "-i", movie,
  "-frames:v", "1", "-q:v", "2", join(output, "watch.jpg")]);
