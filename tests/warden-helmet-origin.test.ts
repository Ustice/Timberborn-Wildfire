import { expect, test } from "bun:test";
import { readFileSync } from "node:fs";
import { inflateSync } from "node:zlib";
import { fields } from "./timbermesh";

const data = new URL("../src/Wildfire.Timberborn/Data/", import.meta.url);

function helmetVertices() {
  const mesh = readFileSync(new URL("Equipment/FireResponse/WardenHelmet.IronTeeth.timbermesh", data));
  const nodes = fields(inflateSync(mesh), 3);
  expect(nodes).toHaveLength(1);
  const node = nodes[0]!;
  expect(fields(node, 3)[0]!.length).toBe(0);
  expect(fields(fields(node, 4)[0]!, 4)[0]!.readFloatLE()).toBe(1);
  for (const axis of [1, 2, 3]) expect(fields(fields(node, 5)[0]!, axis)[0]!.readFloatLE()).toBe(1);
  const positions = fields(node, 7).filter(property => fields(property, 1)[0]!.toString() === "position");
  expect(positions).toHaveLength(1);
  return fields(positions[0]!, 4)[0]!;
}

test("the adult helmet arches over the ears and clears the eyes while shielding the neck", async () => {
  const blueprint = await Bun.file(new URL("Characters/Beaver/BeaverAdult.blueprint.json", data)).json();
  const helmet = blueprint.TemplateAttachmentsSpec["Attachments#append"].find(
    (part: { AttachmentId: string }) => part.AttachmentId === "Wildfire.WardenHelmet.IronTeeth");
  expect(helmet.Parent).toBe("#Head");
  expect(helmet.Rotation).toEqual({ X: -7, Y: 0, Z: 0 });
  expect(helmet.Scale).toEqual({ X: 1, Y: 1, Z: 1 });
  const angle = helmet.Rotation.X * Math.PI / 180;
  const vertices = helmetVertices();
  const points = Array.from({ length: vertices.length / 12 }, (_, i) => {
    const x = vertices.readFloatLE(i * 12);
    const y = vertices.readFloatLE(i * 12 + 4);
    const z = vertices.readFloatLE(i * 12 + 8);
    return {
      x: x + helmet.Position.X,
      y: y * Math.cos(angle) - z * Math.sin(angle) + helmet.Position.Y,
      z: y * Math.sin(angle) + z * Math.cos(angle) + helmet.Position.Z,
    };
  });

  // Character-space limits from the standing spray and four-legged return.
  const bottom = (select: (point: typeof points[number]) => boolean) =>
    Math.min(...points.filter(select).map(p => p.y));
  for (const side of [-1, 1]) {
    expect(Math.max(...points.map(p => p.x * side))).toBeCloseTo(.123, 3);
    expect(bottom(p => p.x * side > .111)).toBeCloseTo(.003, 3);
  }
  expect(bottom(p => p.z > .119)).toBeCloseTo(.018, 3);
  expect(bottom(p => p.z < -.12)).toBeCloseTo(-.043, 3);
  expect(Math.max(...points.map(p => p.y))).toBeCloseTo(.110, 3);
});
