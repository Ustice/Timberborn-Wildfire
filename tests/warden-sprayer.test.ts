import { expect, test } from "bun:test";
import { readFileSync } from "node:fs";
import { inflateSync } from "node:zlib";
import { fields } from "./timbermesh";

const data = new URL("../src/Wildfire.Timberborn/Data/", import.meta.url);
type AxisValues = { X: number; Y: number; Z: number };
type Point = [number, number, number];

function vertices(part: string) {
  const file = new URL(`Equipment/FireResponse/Warden${part}.IronTeeth.timbermesh`, data);
  const nodes = fields(inflateSync(readFileSync(file)), 3);
  expect(nodes).toHaveLength(1);
  const position = fields(nodes[0]!, 7).find(p => fields(p, 1)[0]?.toString() === "position")!;
  const bytes = fields(position, 4)[0]!;
  const points: Point[] = [];
  for (let i = 0; i < bytes.length; i += 12)
    points.push([bytes.readFloatLE(i), bytes.readFloatLE(i + 4), bytes.readFloatLE(i + 8)]);
  return points;
}

test("the tank, hose and stowed wand share one backpack mount", () => {
  const blueprint = JSON.parse(readFileSync(new URL("Characters/Beaver/BeaverAdult.blueprint.json", data), "utf8"));
  const parts = blueprint.TemplateAttachmentsSpec["Attachments#append"] as {
    AttachmentId: string; Parent: string; Position: AxisValues; Rotation: AxisValues; Scale: AxisValues;
  }[];
  const mounts = ["Tank", "Wand", "Hose"].map(part => {
    const { Parent, Position, Rotation, Scale } = parts.find(p => p.AttachmentId === `Wildfire.Warden${part}.IronTeeth`)!;
    return { Parent, Position, Rotation, Scale };
  });
  expect(mounts[0]).toEqual({
    Parent: "#Backpack",
    Position: { X: -.01, Y: .045, Z: .159 },
    Rotation: { X: 67, Y: 180, Z: 0 },
    Scale: { X: .35, Y: .35, Z: .35 },
  });
  expect(mounts[1]).toEqual(mounts[0]);
  expect(mounts[2]).toEqual(mounts[0]);
});

test("both paw grips and the muzzle stay aligned with the deployed carry pose", () => {
  const wand = vertices("Wand");
  // Local Y aims forward. The second grip returns to the opposite paw.
  for (const x of [-.318, -.318 + .238 / .64]) {
    const grip = wand.filter(([u, y]) => Math.abs(u - x) < .04 && y <= .39);
    expect(grip.length).toBeGreaterThan(0);
    const depths = grip.map(p => p[2]);
    expect(Math.min(...depths)).toBeLessThan(-.32);
    expect(Math.max(...depths)).toBeGreaterThan(-.24);
  }
  const rim = wand.filter(p => Math.abs(p[1] - .775) < .00001);
  expect(rim.length).toBeGreaterThanOrEqual(12);
  for (const [x, , z] of rim) expect(Math.hypot(x + .318, z + .356)).toBeCloseTo(.059, 5);
});

test("the hose terminates inside the tank coupling and wand inlet", () => {
  const hose = vertices("Hose");
  for (const [part, x, y, z] of [["Tank", -.2, .22, 0], ["Wand", -.318, .31, -.224]] as const) {
    const ring = hose.filter(([u, v, w]) => Math.abs(Math.hypot(u - x, v - y, w - z) - .023) < .00001);
    expect(ring.length).toBeGreaterThanOrEqual(8);
    const fitting = vertices(part);
    for (const [a, b, c] of ring) {
      const gaps = fitting.map(([u, v, w]) => Math.hypot(u - a, v - b, w - c));
      expect(Math.min(...gaps)).toBeLessThan(.05);
    }
  }
});
