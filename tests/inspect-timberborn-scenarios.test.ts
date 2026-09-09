import { describe, expect, test } from "bun:test";
import { compareWorlds, parseWorld, referenceCandidates, summarizeWorld, type World } from "../scripts/inspect-timberborn-scenarios";

const stationId = "880ae291-2db8-4f5d-960c-415ed3a2add9";
const workerId = "e11a2866-29f3-40f5-96e5-e0df32ff3097";
const missingId = "00000000-0000-0000-0000-000000000001";

// Reduced from the observed 1.1.2.4 supplied/charged Warden archive shapes.
const source = (): World => ({
  GameVersion: "1.1.2.4-52e959e-xsm",
  Singletons: {
    MapSize: { Size: { X: 2, Y: 2 } },
    TerrainMap: { Voxels: { Array: "1 1 1 1 0 0 0 0 0 0 0 0" } },
    WaterMapNew: { Levels: 2, WaterColumns: { Array: "0 0.3:0:0:2:0.3 0 0 0 0 0 0" } },
    WildfireRuntime: { Snapshot: "opaque-state" },
  },
  Entities: [{
    Id: stationId, Template: "Wildfire.WardenStation.IronTeeth",
    Components: {
      BlockObject: { Coordinates: { X: 0, Y: 0, Z: 1 } },
      Workplace: { DesiredWorkers: 1 },
      "Inventory:Wildfire.WardenStation": { Storage: { Goods: [{ Good: "Water", Amount: 20 }] } },
    },
  }, {
    Id: workerId, Template: "BeaverAdult",
    Components: {
      Worker: { Workplace: stationId },
      BehaviorManager: { RunningBehavior: `${stationId}:WardenStation` },
      GoodReserver: { StockReservation: { Inventory: `${stationId}:Inventory:Wildfire.WardenStation` } },
      Citizen: { AssignedDistrict: missingId },
    },
  }],
});

describe("Timberborn scenario serialization inspection", () => {
  test("distinguishes voxel depth, layered fluid planes, and compound water tokens", () => {
    const report = summarizeWorld(parseWorld(source()));
    expect(report.dimensions).toEqual({ width: 2, height: 2, terrainDepth: 3 });
    expect(report.arrays.find(array => array.path.includes("WaterColumns"))).toMatchObject({
      tokens: 8, planes: 2, declaredPlanes: 2, tokenArities: { "1": 7, "5": 1 }, examples: ["0.3:0:0:2:0.3"],
    });
    expect(report.wildfireSnapshot).toMatchObject({ stringLength: 12 });
    expect(JSON.stringify(report)).not.toContain("opaque-state");
  });

  test("retains named inventory identity and sparse component fields", () => {
    const report = summarizeWorld(parseWorld(source()));
    expect(report.inventories).toEqual([{
      entityId: stationId, template: "Wildfire.WardenStation.IronTeeth",
      component: "Inventory:Wildfire.WardenStation", goods: [{ Good: "Water", Amount: 20 }],
    }]);
    expect(report.templates["Wildfire.WardenStation.IronTeeth"].fields["Inventory:Wildfire.WardenStation.Storage.Goods[].Amount"])
      .toEqual(["number"]);
    expect(report.templates["Wildfire.WardenStation.IronTeeth"].components).not.toHaveProperty("Constructible");
  });

  test("finds bare and component references, preserving colon-qualified inventory names", () => {
    const world = parseWorld(source());
    const references = referenceCandidates(world);
    expect(references).toHaveLength(4);
    expect(references.find(reference => reference.component?.startsWith("Inventory:"))).toMatchObject({
      target: stationId, component: "Inventory:Wildfire.WardenStation", targetExists: true,
    });
    expect(summarizeWorld(world).references.unresolvedCandidates).toHaveLength(1);
  });

  test("aligns entities by identity and ignores serialization key and entity ordering", () => {
    const before = parseWorld(source());
    const after = parseWorld(source());
    after.Entities.reverse();
    after.Entities[1].Components = Object.fromEntries(Object.entries(after.Entities[1].Components).reverse());
    expect(compareWorlds(before, after).changed.count).toBe(0);
    expect(compareWorlds(before, after).changedSingletons).toEqual([]);
  });

  test("isolates supplied-to-charged inventory changes without mutating either input", () => {
    const before = parseWorld(source());
    const after = parseWorld(source());
    after.Entities[0].Components["Inventory:Wildfire.WardenStation"] = { Storage: { Goods: [{ Good: "Water", Amount: 19 }] } };
    after.Entities[1].Components["Inventory:Wildfire.WardenEquipment"] = { Storage: { Goods: [{ Good: "Water", Amount: 1 }] } };
    after.Entities[1].Components["Wildfire.WardenExecutor"] = { Phase: 5, Station: `${stationId}:WardenStation` };
    const original = JSON.stringify([before, after]);
    const comparison = compareWorlds(before, after);
    expect(comparison.changed.componentCounts).toEqual({
      "Inventory:Wildfire.WardenStation": 1, "Inventory:Wildfire.WardenEquipment": 1, "Wildfire.WardenExecutor": 1,
    });
    expect(comparison.added.count).toBe(0);
    expect(comparison.removed.count).toBe(0);
    expect(JSON.stringify([before, after])).toBe(original);
  });

  test("reports additions, removals, version changes, and ambiguous identity", () => {
    const before = parseWorld(source());
    const after = parseWorld(source());
    after.GameVersion = "other-version";
    after.Entities[0].Id = missingId;
    const result = compareWorlds(before, after);
    expect(result.sameVersion).toBe(false);
    expect(result.added.ids).toEqual([missingId]);
    expect(result.removed.ids).toEqual([stationId]);
    after.Entities.push(after.Entities[0]);
    expect(summarizeWorld(after).duplicateIds).toEqual([missingId]);
    expect(() => compareWorlds(before, after)).toThrow("duplicate IDs");
  });

  test("rejects malformed entity envelopes instead of silently dropping them", () => {
    expect(() => parseWorld({ GameVersion: "v", Singletons: {}, Entities: [{}] })).toThrow("Entities[0]");
    expect(() => parseWorld(undefined)).toThrow("world.json");
  });
});
