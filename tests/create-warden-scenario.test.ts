import { describe, expect, test } from "bun:test";
import { createFolktailsWorld, createWardenWorld } from "../scripts/create-warden-scenario";
import { type World } from "../scripts/inspect-timberborn-scenarios";
import { verifyWardenWorld } from "../scripts/verify-warden-scenario";

const centerId = "fd6deb9f-d87d-423e-b9f0-be747fdd6da2";
const treeId = "00000000-0000-4000-8000-000000000001";
const source = (): World => ({
  GameVersion: "1.1.2.4-52e959e-xsm",
  Singletons: {
    MapSize: { Size: { X: 100, Y: 50 } },
    TerrainMap: { Voxels: { Array: Array.from({ length: 115000 }, (_, i) => i < 20000 ? "1" : "0").join(" ") } },
    WaterMapNew: { Levels: 2, WaterColumns: { Array: Array(10000).fill("0").join(" ") }, ColumnOutflows: { Array: "preserved" } },
    WildfireRuntime: { Snapshot: "old incident" },
  },
  Entities: [
    { Id: centerId, Template: "DistrictCenter.IronTeeth", Components: { BlockObject: { Coordinates: { X: 34, Y: 28, Z: 4 } } } },
    { Id: treeId, Template: "Pine", Components: { BlockObject: { Coordinates: { X: 24, Y: 14, Z: 4 } } } },
    { Id: "00000000-0000-4000-8000-000000000002", Template: "BeaverAdult", Components: { Citizen: { AssignedDistrict: centerId } } },
  ],
});

describe("bounded Warden save authoring", () => {
  test("Folktails preserves actual citizens and jobs while adding native donor and return storage", () => {
    const before = source();
    const center = before.Entities[0];
    center.Id = "7f569de1-dcbe-4761-a086-93260b3e46b4";
    center.Template = "DistrictCenter.Folktails";
    before.Entities[2].Components = { Citizen: { AssignedDistrict: center.Id }, Worker: { Workplace: center.Id }, BehaviorManager: { NativeJob: "preserved" } };
    const { world, manifest } = createFolktailsWorld(before);
    expect(world.Entities.find(e => e.Id === before.Entities[2].Id)).toEqual(before.Entities[2]);
    expect(world.Singletons.WaterMapNew).toEqual(before.Singletons.WaterMapNew);
    expect(manifest.profile).toBe("folktails-clearing-v1");
    expect(world.Entities.some(e => e.Template.includes("IronTeeth") || e.Template.includes("WardenStation"))).toBe(false);
    expect(world.Entities.filter(e => e.Template === "SmallTank.Folktails")).toHaveLength(1);
    expect(world.Entities.filter(e => e.Template === "MediumTank.Folktails")).toHaveLength(1);
    expect(verifyWardenWorld(world, manifest).passed).toBe(true);
    expect(() => createWardenWorld(before)).toThrow("Expected healthy-base district");
  });
  test("creates fresh identities, supplies and real voxels while preserving native population and water", () => {
    const before = source();
    const original = JSON.stringify(before);
    const { world, manifest } = createWardenWorld(before);
    expect(JSON.stringify(before)).toBe(original);
    expect(world.Singletons.WaterMapNew).toEqual(before.Singletons.WaterMapNew);
    expect(world.Singletons.WildfireRuntime).toBeUndefined();
    expect(manifest.terrainAdded).toHaveLength(4);
    const oldVoxels = JSON.stringify(before.Singletons.TerrainMap);
    expect(JSON.stringify(world.Singletons.TerrainMap)).not.toBe(oldVoxels);
    expect(manifest.populationIds).toEqual([before.Entities[2].Id]);
    expect(world.Entities.find(e => e.Id === before.Entities[2].Id)).toEqual(before.Entities[2]);
    expect(manifest.removedVegetation).toEqual([treeId]);
    const station = world.Entities.find(e => e.Template.includes("WardenStation"))!;
    expect(station.Components.BlockObjectState).toBeUndefined(); // native missing => finished
    expect(station.Components.Constructible).toBeUndefined();
    expect(manifest.initialWardenWater).toBe(0); // native hauling is part of acceptance
    const tanks = world.Entities.filter(e => e.Template === "SmallTank.IronTeeth");
    expect(tanks).toHaveLength(2);
    expect(tanks[0].Components["Inventory:Stockpile"]).toEqual({ Storage: { Goods: [{ Good: "Water", Amount: 30 }] } });
    const second = createWardenWorld(before).manifest;
    expect(second.expected.some(e => manifest.expected.some(first => e.id === first.id))).toBe(false);
  });

  test("refuses incompatible worlds and existing incidents", () => {
    const wrongVersion = source(); wrongVersion.GameVersion = "1.0.13.1";
    expect(() => createWardenWorld(wrongVersion)).toThrow("1.1.2.4");
    const active = source(); active.Entities[2].Components["Wildfire.WardenExecutor"] = { Phase: 3 };
    expect(() => createWardenWorld(active)).toThrow("Active/previous");
  });

  test("native survivor verifier rejects disappearing or unfinished buildings and lost beavers", () => {
    const { world, manifest } = createWardenWorld(source());
    expect(verifyWardenWorld(world, manifest).passed).toBe(true);
    const stationId = manifest.expected.find(e => e.label === "warden")!.id;
    world.Entities.find(e => e.Id === stationId)!.Components.BlockObjectState = { Finished: false };
    expect(verifyWardenWorld(world, manifest).failures).toContain("unfinished: warden");
    world.Entities = world.Entities.filter(e => e.Id !== stationId && !manifest.populationIds.includes(e.Id));
    const report = verifyWardenWorld(world, manifest);
    expect(report.passed).toBe(false);
    expect(report.survivingOriginalBeavers).toBe(0);
    expect(report.survivingExpectedEntities).toBe(manifest.expected.length - 1);
  });

  test("accepts the native Path alias migration while rejecting unrelated template changes", () => {
    const { world, manifest } = createWardenWorld(source());
    const expected = manifest.expected.find(e => e.label.startsWith("path-"))!;
    expected.template = "Path.IronTeeth";
    const path = world.Entities.find(e => e.Id === expected.id)!;
    path.Template = "Path";
    expect(verifyWardenWorld(world, manifest).passed).toBe(true);
    path.Template = "Slope";
    expect(verifyWardenWorld(world, manifest).passed).toBe(false);
  });

  test("refuses referenced vegetation and nonvegetation obstacles", () => {
    const referenced = source(); referenced.Entities[2].Components.TestJob = { Target: treeId };
    expect(() => createWardenWorld(referenced)).toThrow("referenced vegetation");
    const blocked = source(); blocked.Entities[1].Template = "Barrack.IronTeeth";
    expect(() => createWardenWorld(blocked)).toThrow("Existing object blocks");
  });

  test("refuses unsupported buildings and edits to wet columns on any layer", () => {
    const unsupported = source();
    unsupported.Singletons.TerrainMap = { Voxels: { Array: Array(115000).fill("0").join(" ") } };
    expect(() => createWardenWorld(unsupported)).toThrow("Unsupported");
    const wet = source(); const columns = Array(10000).fill("0"); columns[5720] = "0.1:0:0:4:0.1";
    wet.Singletons.WaterMapNew = { Levels: 2, WaterColumns: { Array: columns.join(" ") } };
    expect(() => createWardenWorld(wet)).toThrow("dry, flat");
  });
});
