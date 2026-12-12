import { mkdirSync, readFileSync, symlinkSync } from "node:fs";
import { join } from "node:path";
import assert from "node:assert/strict";

export function label(title: string, step: number, burning: number | undefined, caption: string) {
  assert(burning !== undefined);
  return `<svg xmlns="http://www.w3.org/2000/svg" width="960" height="74">
      <rect width="960" height="74" fill="#0b151b"/>
      <g font-family="Arial" font-size="33" fill="#e3edef">
        <text x="20" y="48" font-weight="bold">${title}</text>
        <text x="242" y="48" fill="#addbff">${(step * .15).toFixed(1)} s</text>
        <text x="455" y="48" fill="#ffbd69">${burning} burning</text>
        <text x="940" y="48" text-anchor="end" fill="#94dacc">${caption}</text>
      </g></svg>`;
}

export function run(cmd: string[], stdin?: Uint8Array) {
  const result = Bun.spawnSync({ cmd, stdin, stdout: "inherit", stderr: "inherit" });
  assert(result.success, cmd[0] + " failed");
}

export function pairedFilm(dirs: [string,string], ticks: number[], rows: [string[],string[]],
    output: string, name: "walls" | "ridge") {
  mkdirSync(output);
  const inputs = rows.flatMap((frames,i) => filmInputs(dirs[i], ticks, frames, join(output, String(i))));
  const crop = "crop=1200:750:340:112,scale=960:600:flags=lanczos,setsar=1";
  run(["ffmpeg", "-nostdin", "-v", "error", ...inputs, "-filter_complex",
    `[1:v]${crop}[a];[3:v]${crop}[b];[0:v][a][2:v][b]vstack=inputs=4,format=yuv420p`,
    "-c:v", "libx264", "-crf", "18", "-movflags", "+faststart", join(output, name + ".mp4")]);
}

export function filmInputs(dir: string, ticks: number[], frames: string[], folder: string) {
  mkdirSync(folder);
  assert.equal(frames.length,ticks.length);
  for (const [i, svg] of frames.entries()) {
    const file = join(dir, `film-${String(ticks[i]).padStart(4, "0")}.png`);
    const bytes = readFileSync(file);
    assert.equal(bytes.readUInt32BE(16), 1920);
    assert.equal(bytes.readUInt32BE(20), 1080);
    symlinkSync(file, join(folder, `native-${i}.png`));
    run(["rsvg-convert", "-o", join(folder, `label-${i}.png`)], Buffer.from(svg));
  }
  return ["label", "native"].flatMap(part =>
    ["-framerate", "12", "-i", join(folder, part + "-%d.png")]);
}
