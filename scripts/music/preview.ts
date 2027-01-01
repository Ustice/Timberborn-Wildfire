// Build a portable listening copy. Keep local recordings out of source control.
import { join } from "node:path";

const directory = Bun.argv[2];
if (!directory) throw new Error("Pass the folder of MP3 listening copies");

const files = ["Embers-on-the-Wind", "Millrace", "Smoke-Over-Willow-Bend", "Loose-Peg", "Reed-Call"];
const clips = await Promise.all(files.map(async name => {
  const data = await Bun.file(join(directory, name + ".mp3")).arrayBuffer();
  return Buffer.from(data).toString("base64");
}));
const template = await Bun.file(join(import.meta.dir, "player.html")).text();
await Bun.write(join(directory, "Wildfire.html"), template.replace("/*audio*/", JSON.stringify(clips)));
