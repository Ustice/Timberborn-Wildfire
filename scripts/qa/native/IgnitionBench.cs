using System.Collections.Immutable;
using System.Runtime.Serialization;
using Timberborn.BlockSystem;
using Timberborn.Buildings;
using Timberborn.Goods;
using Timberborn.InventorySystem;
using Timberborn.Localization;
using Timberborn.Workshops;
using Timberborn.WorkSystem;
using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.Ignition;
using Wildfire.Timberborn.Runtime;
using static Wildfire.Research.NativeBench;

namespace Wildfire.Research;

internal static class IgnitionBench
{
    internal static void Run()
    {
        WorkshopActivity();
        SourceRotation();
        SourceAlerts();
    }

    private static void SourceAlerts()
    {
        var loc = (ILoc)Activator.CreateInstance(typeof(ILoc).Assembly.GetType("Timberborn.Localization.Loc", true), true);
        loc.Initialize(new Dictionary<string, string>
        {
            ["Workshop"] = "Bakery", ["Tree"] = "Pine",
            ["Wildfire.Spark.NamedWorkshopAlert"] = "Sparks from {0}",
            ["Wildfire.Spark.NamedDeadAlert"] = "Dry {0}",
            ["Wildfire.Spark.DeadAlert"] = "Dead plants"
        });
        string Alert(NaturalIgnitionKind kind, string key) => TimberbornFireRuntime.DescribeSpark(loc, kind, key);
        Require(Alert(NaturalIgnitionKind.FireUsingBuilding, "Workshop") == "Sparks from Bakery" &&
            Alert(NaturalIgnitionKind.DeadVegetation, "Tree") == "Dry Pine" &&
            Alert(NaturalIgnitionKind.DeadVegetation, null) == "Dead plants", "Wrong natural ignition label");
        Debug.Log("BENCH named workshop and dead plant warnings with fallback");
    }

    private static void SourceRotation()
    {
        var registry = new NaturalIgnitionRegistry();
        NaturalIgnitionSource Register(int id, NaturalIgnitionKind kind)
        {
            var source = new NaturalIgnitionSource(registry);
            Set(source, "<Id>k__BackingField", new Guid(id, 0, 0, new byte[8]));
            Set(source, "<Kind>k__BackingField", kind);
            registry.Add(source);
            return source;
        }

        // A forest and a small industrial district, with workshops outside the
        // first mixed window. Registration order must not affect the sample.
        var shops = Enumerable.Range(2012, 8).Select(i => Register(i, NaturalIgnitionKind.FireUsingBuilding)).ToArray();
        var trees = Enumerable.Range(1, 2011).Reverse().Select(i => Register(i, NaturalIgnitionKind.DeadVegetation)).ToArray();
        var seen = new HashSet<Guid>();
        for (uint turn = 1; turn <= 36; turn++)
        {
            var sample = registry.Observe(turn).ToArray();
            Require(sample.Select(s => s.Id).Distinct().Count() == 64, "Repeated or missing ignition owner");
            Require(sample.Count(s => s.Kind == NaturalIgnitionKind.FireUsingBuilding) == 8,
                "Forest displaced a workshop");
            foreach (var source in sample) seen.Add(source.Id);
        }
        Require(seen.Count == 2019, "Starved vegetation");

        var expansion = Enumerable.Range(2020, 8).Reverse()
            .Select(i => Register(i, NaturalIgnitionKind.FireUsingBuilding)).ToArray();
        ShortShift(registry);
        foreach (var shop in expansion) shop.DeleteEntity();

        var extra = Register(2020, NaturalIgnitionKind.FireUsingBuilding);
        Guid[] Workshops() => registry.Observe(uint.MaxValue).Where(s => s.Kind == NaturalIgnitionKind.FireUsingBuilding)
            .Select(s => s.Id).ToArray();
        var before = Workshops();
        var cycle = registry.Review(NaturalIgnitionKind.FireUsingBuilding, shops[6].Id);
        Require(cycle.SequenceEqual(shops.Skip(7).Append(extra).Concat(shops.Take(7))),
            "Player workshop search failed to start after selection or wrap exactly once");

        using var search = registry.Review(NaturalIgnitionKind.DeadVegetation, trees[501].Id).GetEnumerator();
        Require(search.MoveNext() && search.Current == trees[500], "Wrong first plant in player search");
        foreach (var tree in trees.Take(500)) tree.DeleteEntity();
        Require(search.MoveNext() && search.Current == trees[2010], "Search visited a harvested tree");
        Require(!registry.Review(NaturalIgnitionKind.DeadVegetation, trees[500].Id).Any(s => s == extra),
            "Workshop appeared in dead vegetation search");
        Require(before.Length == 8 && before.SequenceEqual(Workshops()), "Tree harvest changed workshop rotation");
        foreach (var tree in trees.Skip(500)) tree.DeleteEntity();
        extra.DeleteEntity();
        Require(registry.Observe(1).Select(s => s.Id).SequenceEqual(shops.Select(s => s.Id)), "Stale owner after deletion");
        // Sample the workshops before the final tree disappears. Its empty
        // registry must never be indexed with the preceding window size.
        var last = Register(1, NaturalIgnitionKind.DeadVegetation);
        using var opportunity = registry.Observe(1).GetEnumerator();
        foreach (var shop in shops)
            Require(opportunity.MoveNext() && opportunity.Current == shop, "Workshop order changed");
        last.DeleteEntity();
        Require(!opportunity.MoveNext(), "Harvested plant survived the ignition survey");

        registry.Unload();
        Require(registry.Count == 0 && !registry.Observe(1).Any(), "Stale settlement after unload");
        Debug.Log("BENCH ignition 8 workshops and 2011 plants covered in 36 checks");
    }

    private static void ShortShift(NaturalIgnitionRegistry registry)
    {
        // Adopt the settlement two hours before work. The next two on-duty
        // opportunities used to visit the same eight workshops indefinitely.
        var clock = BucketWalkBench.Clock();
        var hours = new WorkingHoursManager(null, clock, null);
        Set(hours, "_startHours", 2f);
        Set(hours, "_workedPartOfDay", 2f / 24);
        Set(hours, "<EndHours>k__BackingField", 4f);
        uint interval = NaturalIgnitionParameters.Default.IntervalTicks * 5 / 3;
        var seen = new HashSet<Guid>();
        for (uint turn = 1; turn <= 24; turn++)
        {
            Set(clock, "_ticksPassedToday", (int)(turn * interval % 768));
            if (!hours.AreWorkingHours) continue;
            foreach (var source in registry.Observe(turn))
                if (source.Kind == NaturalIgnitionKind.FireUsingBuilding) seen.Add(source.Id);
        }
        Require(seen.Count == 16, "Workshop rotation missed a two-hour shift");
        Debug.Log("BENCH ignition 16 workshops inspected during short shifts");
    }

    private static void WorkshopActivity()
    {
        var building = new GameObject("Workshop");
        var beaver = new GameObject("Operator");
        try
        {
            var source = new NaturalIgnitionSource(new NaturalIgnitionRegistry());
            var block = Empty<BlockObject>();
            var state = FormatterServices.GetUninitializedObject(typeof(BlockObject).Assembly.GetType(
                "Timberborn.BlockSystem.BlockObjectState", true));
            SetState(state, "_state", "Finished");
            Set(block, "_blockObjectState", state);
            Set(block, "<PositionedBlocks>k__BackingField", Empty<PositionedBlocks>());
            var factory = Empty<Manufactory>();
            var workplace = Empty<Workplace>();
            var pause = Empty<PausableBuilding>();
            var stock = Empty<Inventory>();
            Bind(building, source, block, factory, workplace, pause, stock, new Inventories());
            Set(source, "<Kind>k__BackingField", NaturalIgnitionKind.FireUsingBuilding);
            Set(source, "_block", block);
            Set(source, "_factory", factory);
            Set(source, "_workplace", workplace);
            var worker = Empty<Worker>();
            var hours = Empty<WorkerWorkingHours>();
            Bind(beaver, worker, hours);
            var workers = new List<Worker> { worker };
            Set(workplace, "_assignedWorkers", workers);
            Set(worker, "<Workplace>k__BackingField", workplace);
            Set(hours, "_ignoreWorkingHours", true);
            worker.EnableComponent();
            workplace.EnableComponent();

            Require(!source.Active, "Workshop without a recipe was active");
            var recipe = Empty<RecipeSpec>();
            Set(recipe, "<Ingredients>k__BackingField", ImmutableArray<GoodAmountSpec>.Empty);
            Set(recipe, "<Products>k__BackingField", ImmutableArray<GoodAmountSpec>.Empty);
            Set(recipe, "<Fuel>k__BackingField", "Log");
            Set(factory, "<CurrentRecipe>k__BackingField", recipe);
            Set(factory, "_manufactoryLimiters", new List<IManufactoryLimiter>());
            ConfigureStorage(stock, Goods("Log"), "Log", "Fuel");
            Set(factory, "<Inventory>k__BackingField", stock);
            Require(!source.Active, "A recipe that burns no fuel could spark");
            Set(recipe, "<FuelCapacity>k__BackingField", 1);
            Require(!source.Active, "Workshop without fuel was active");
            Set(factory, "<FuelRemaining>k__BackingField", 0.5f);
            Require(source.Active, "Operating workshop was inactive");
            Set(pause, "<Paused>k__BackingField", true);
            Require(!source.Active, "Paused workshop was active");
            Set(pause, "<Paused>k__BackingField", false);
            workers.Clear();
            Require(!source.Active, "Empty workshop was active");
            Debug.Log("BENCH ignition workshop recipe, fuel, staffing and pause");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(beaver);
            UnityEngine.Object.DestroyImmediate(building);
        }
    }
}
