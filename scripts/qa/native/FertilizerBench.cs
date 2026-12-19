using System.Collections.Immutable;
using Timberborn.BehaviorSystem;
using Timberborn.BlockSystem;
using Timberborn.BlueprintSystem;
using Timberborn.Coordinates;
using Timberborn.NaturalResources;
using Timberborn.Planting;
using Timberborn.TemplateSystem;
using Timberborn.WalkingSystem;
using Timberborn.WorkSystem;
using UnityEngine;
using Wildfire.Timberborn.Compatibility;
using Wildfire.Timberborn.Fertilizer;
using Wildfire.Timberborn.Tools;
using Wildfire.Timberborn.Resources;
using static Wildfire.Research.NativeBench;

namespace Wildfire.Research;

// Supply the chosen, validated plot and an arrived worker. Exercise real
// reservations and the transfer to Timberborn's timed planting executor.
internal static class FertilizerBench
{
    internal static void Run()
    {
        foreach (string species in new[] { "Carrot", "Pine" })
        {
            var worker = new GameObject("Planter");
            var farm = new GameObject("Workplace");
            try { Handoff(worker, farm, species); }
            finally
            {
                UnityEngine.Object.DestroyImmediate(worker);
                UnityEngine.Object.DestroyImmediate(farm);
            }
        }
    }

    private static void Handoff(GameObject host, GameObject farm, string species)
    {
        var tile = new Vector3Int(3, 3, 1);
        var blueprint = new Blueprint(species, new ComponentSpec[] {
            new TemplateSpec { TemplateName = species }, new PlantableSpec { PlantTimeInHours = .2f },
            new BlockObjectSpec { Size = Vector3Int.one, Blocks = ImmutableArray.Create(
                new BlockSpec { MatterBelow = MatterBelow.Ground, Occupations = BlockOccupations.Bottom }) }
        }, ImmutableArray<Blueprint>.Empty);
        var templates = new TemplateNameMapper(null);
        Set(templates, "_templates", new Dictionary<string, TemplateSpec> { [species] = blueprint.GetSpec<TemplateSpec>() });
        var world = new BenchWaterMap(new(9, 9, 5));
        var validator = new BlockValidator(world.Blocks, new MatterBelowValidator(world.Blocks, world.Ground, null), world.Ground, null);
        var spawning = new SpawnValidationService(null, validator, null, templates, Array.Empty<ISpawnValidator>());
        var service = new PlantingService(null, world.Ground, null, spawning, null, null, world.Blocks);
        var map = new PlantingMap(new(9, 9, 5));
        map.SetResource(tile, species);
        Set(service, "_plantingMap", map);
        service.UnreservePlantingCoordinates(tile);
        var spot = service.GetSpotAt(tile).Value;
        var runtime = new ResponseBoard().Runtime(new NativeResourceCoordinator());
        var marks = new TimberbornFertilizeDesignationService(null);
        var brush = new TimberbornFertilizeTool(runtime, marks, null, null, null, null, null,
            service, world.Blocks, null, null, null, null);
        var upper = tile + new Vector3Int(0, 0, 3);
        map.SetResource(upper, species);
        var area = new[] { tile, tile, Vector3Int.zero };
        foreach (var plot in brush.Selection(area, false)) marks.AddFertilizeDesignation(plot.Cell);
        Require(marks.FertilizeDesignationCount == 1 && !brush.Selection(area, false).Any() &&
            brush.Selection(new[] { upper }, false).Single().Soil == upper, "Duplicated mark or wrong layer");
        map.UnsetResource(tile);
        Require(brush.Selection(new[] { tile, upper }, true).Single().Soil == tile, "Cannot erase fallow plot");
        map.SetResource(tile, species);
        var workplace = Empty<Workplace>();
        var type = typeof(PlantingSpot).Assembly.GetType("Timberborn.Planting.PlantingSpotFinder", true);
        Bind(farm, workplace, System.Runtime.Serialization.FormatterServices.GetUninitializedObject(type));
        Require(NativePlanting.For(workplace) != null, "Native planting finder binding");
        var finder = new NativePlanting(_ => spot, (s, _) => s.Coordinates == tile);
        Require(PlantingTrip.Restore(service, finder, tile, _ => false) == null &&
            PlantingTrip.Restore(service, finder, upper, _ => true) == null &&
            PlantingTrip.Restore(service, finder with { Valid = (_, _) => false }, tile, _ => true) == null,
            "Reload claimed an incompatible, missing or invalid plot");
        var trip = PlantingTrip.Restore(service, finder, tile, name => name == species);
        Require(trip != null && trip.Ground == tile, "Reload lost marked planting site");
        trip.Reserve();
        Require(!service.GetSpotAt(tile).HasValue && trip.CanPlant &&
            PlantingTrip.Restore(service, finder, tile, _ => true) == null, "Missing or stolen planting reservation");
        trip.Release();
        Require(service.GetSpotAt(tile).HasValue, "Plot not released");

        var worker = Empty<Worker>();
        Set(worker, "<Workplace>k__BackingField", workplace);
        Set(worker, "_workingSpeedMultiplier", 1f);
        var actor = new BehaviorAgent();
        var fertilizer = new FertilizerBehavior();
        var planter = new Planter(service);
        var planting = new PlantBehavior(service);
        var sow = new PlantExecutor(BucketWalkBench.Clock(), templates, null, service, validator);
        var walk = new WalkToPositionExecutor(new PositionDestinationFactory(new FlatNavigation(), null));
        host.transform.position = CoordinateSystem.GridToWorldCentered(tile);
        WalkRig.Dry(host, out _, actor, worker, fertilizer, planter, planting, sow, walk);
        planting.Awake();
        sow.Awake();
        walk.Awake();
        fertilizer.PlantNext(tile);
        var decision = fertilizer.Decide(actor);
        Require(decision.Behavior == planting && decision.Executor == sow && sow.IsPlanting &&
            !planter.PlantingCoordinates.HasValue && !service.GetSpotAt(tile).HasValue,
            $"Failed to start native planting for {species}, executor={decision.Executor}");
        Require(fertilizer.Decide(actor).ShouldReleaseNow, "Repeated planting");
        Debug.Log("BENCH plant after fertilizer " + species);
    }
}
