import { expect, test } from "bun:test";
import { readdirSync, readFileSync } from "node:fs";
import { inflateSync } from "node:zlib";
import { fields } from "./timbermesh";

const data = new URL("../src/Wildfire.Timberborn/Data/", import.meta.url);

// The art preview adds the opposite faction's atlases for side-by-side display.
// Normal settlements cannot depend on those extra materials being present.
for (const folder of ["Buildings", "Equipment"]) {
  const models = new URL(folder + "/FireResponse/", data);
  for (const name of readdirSync(models).filter(file => file.endsWith(".timbermesh"))) {
    test(name + " uses only its own faction's atlas or shared materials", () => {
      const faction = name.split(".").at(-2);
      if (faction !== "IronTeeth" && faction !== "Folktails") throw new Error("Missing faction in " + name);
      const model = inflateSync(readFileSync(new URL(name, models)));
      const meshes = fields(model, 3).flatMap(node => fields(node, 8));
      expect(meshes.length).toBeGreaterThan(0);
      for (const mesh of meshes) {
        const material = fields(mesh, 2)[0]?.toString();
        expect(material).toBeTruthy();
        const suffix = material?.match(/\.(Folktails|IronTeeth)$/);
        if (suffix) expect(suffix[1]).toBe(faction);
      }
    });
  }
}

test("the player carries one equipment model per adult response attachment", () => {
  const adult = new URL("Characters/Beaver/BeaverAdult.blueprint.json", data);
  const { TemplateAttachmentsSpec } = JSON.parse(readFileSync(adult, "utf8"));
  const prefix = "Wildfire/Characters/Attachments/";
  const attachments: { Prefab: string }[] = TemplateAttachmentsSpec["Attachments#append"];
  const required = attachments.filter(({ Prefab }) => Prefab.startsWith(prefix))
    .map(({ Prefab }) => Prefab.slice(prefix.length) + ".timbermesh");
  const models = readdirSync(new URL("Equipment/FireResponse/", data))
    .filter(name => name.endsWith(".timbermesh"));
  expect(required.length).toBeGreaterThan(0);
  expect(models.sort()).toEqual(required.sort());
});
