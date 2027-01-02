using System.Collections;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;

namespace Wildfire.Timberborn.Tests;

public sealed class NativeRetainedTreeMaterialEvidenceTests
{
    [Fact]
    public void ActualPineCuttableCompositionPreservesKnownMaterialEvidenceWithoutReadingPublicZeroAsEmpty()
    {
        using var f = new Fixture();
        Assert.True(f.Observe());
        int events = 0;
        f.Native.YielderType.GetEvent("YieldAdded")!.AddEventHandler(f.Yielder, (EventHandler)((_, _) => events++));
        f.Native.YielderType.GetEvent("YieldDecreased")!.AddEventHandler(f.Yielder, (EventHandler)((_, _) => events++));
        f.Native.YielderType.GetMethod("Disable")!.Invoke(f.Yielder, null);
        Assert.Equal(0, f.Native.Quantity(f.Yielder));
        Assert.True(f.Observe());
        Assert.Equal(2, f.Native.RawQuantity(f.Yielder));
        f.Native.YielderType.GetMethod("Enable")!.Invoke(f.Yielder, null);
        Assert.Equal(2, f.Native.Quantity(f.Yielder));
        Assert.True(f.Observe());
        Assert.Equal(0, events);
    }

    [Theory]
    [InlineData("disabled-wood", true, false, false)]
    [InlineData("empty", true, true, true)]
    [InlineData("stock", true, true, false)]
    [InlineData("captured-stock", true, true, false)]
    [InlineData("blocked-leftover", true, false, false)]
    [InlineData("foreign-inventory", true, false, false)]
    [InlineData("foreign-stack", true, false, false)]
    [InlineData("missing-stack", true, false, false)]
    [InlineData("removal-policy", false, false, false)]
    public void EmptyRemnantRequiresRemovedWoodAndItsOwnEmptyNativeStack(
        string state, bool retained, bool harvested, bool empty)
    {
        using var f = new Fixture(capturedStock: state == "captured-stock");
        var (stack, inventory) = f.AttachStack();
        if (state == "disabled-wood") f.Native.EnabledField.SetValue(f.Yielder, false);
        else f.Native.YielderType.GetMethod("RemoveRemainingYield")!.Invoke(f.Yielder, null);
        if (state == "stock") f.AddLog(inventory);
        if (state == "blocked-leftover") f.Cuttable.GetType().GetMethod("BlockLeftoverModel")!.Invoke(f.Cuttable, null);
        if (state == "foreign-inventory") f.GiveForeignOwner(inventory);
        if (state == "foreign-stack") f.GiveForeignOwner(stack);
        if (state == "missing-stack") f.Indices[stack.GetType()] = null;
        if (state == "removal-policy") f.Components.Add(Activator.CreateInstance(
            f.Native.Type("Timberborn.Cutting", "Timberborn.Cutting.DeadCuttableYieldRemoverSpec"))!);
        Assert.Equal((retained, harvested, empty), f.Lifecycle());
        Assert.Equal(harvested, f.ObserveHarvest());
    }

    [Theory]
    [InlineData("empty", true)]
    [InlineData("standing", false)]
    [InlineData("captured-stock", false)]
    [InlineData("delivery", false)]
    [InlineData("foreign-inventory", false)]
    [InlineData("foreign-stack", false)]
    [InlineData("missing-stack", false)]
    public void MatchedRemnantStillNeedsItsOwnEmptyStack(string state, bool empty)
    {
        using var f = new Fixture(capturedStock: state == "captured-stock", harvested: state != "standing");
        var (stack, inventory) = f.AttachStack();
        if (state == "delivery")
        {
            Assert.True(f.MatchedEmpty());
            f.AddLog(inventory);
        }
        if (state == "foreign-inventory") f.GiveForeignOwner(inventory);
        if (state == "foreign-stack") f.GiveForeignOwner(stack);
        if (state == "missing-stack") f.Indices[stack.GetType()] = null;
        Assert.Equal(empty, f.MatchedEmpty());
        Assert.Equal(empty, f.Lifecycle().Empty);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void HarvestComponentsResolvingToTheSameEntityCanStillHaveSeparateCaches(bool splitInventory)
    {
        using var f = new Fixture(harvested: true);
        var (stack, inventory) = f.AttachStack();
        NativePartialYieldFixture.Set(inventory, "<ComponentName>k__BackingField", "GoodStack");
        var matches = f.CaptureStackCheck(inventory);
        var owner = f.Native.GroupOwner(f.Entity).GetType();
        const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
        var worker = owner.GetMethod("SharedCacheOnly", flags)!.Invoke(null, [f.Entity])!;
        bool supported = owner.GetField("Cache", flags)!.GetValue(null) is not null;
        Assert.Equal(supported, matches(worker));

        var separate = splitInventory ? inventory : stack;
        f.SplitCache(separate, f.Entity);
        Assert.True(matches(f.Native.GroupOwner(f.Entity)));
        Assert.False(matches(worker));
        f.ShareOwner(separate);
        Assert.Equal(supported, matches(worker));
    }

    [Theory]
    [InlineData("name")]
    [InlineData("reference")]
    [InlineData("inventory-owner")]
    [InlineData("stack-owner")]
    public void RetainedHarvestStackRequiresTheDeclaredInventoryAndBothOwners(string change)
    {
        using var f = new Fixture();
        var (stack, inventory) = f.AttachStack();
        NativePartialYieldFixture.Set(inventory, "<ComponentName>k__BackingField", "GoodStack");
        var check = f.CaptureStackCheck(inventory);
        bool Matches() => check(f.Native.GroupOwner(f.Entity));
        Assert.True(Matches());

        if (change == "name") NativePartialYieldFixture.Set(inventory, "<ComponentName>k__BackingField", "Changed");
        if (change == "inventory-owner") f.GiveForeignOwner(inventory);
        if (change == "stack-owner") f.GiveForeignOwner(stack);
        if (change == "reference")
        {
            // The replacement has the same name and owner as the original.
            var replacement = RuntimeHelpers.GetUninitializedObject(inventory.GetType());
            NativePartialYieldFixture.Set(replacement, "<ComponentName>k__BackingField", "GoodStack");
            f.ShareOwner(replacement);
            NativePartialYieldFixture.Set(stack, "<Inventory>k__BackingField", replacement);
        }
        Assert.False(Matches());
    }

    [Theory]
    [InlineData("life")]
    [InlineData("cut")]
    [InlineData("decorator")]
    [InlineData("owner")]
    public void HarvestProofRechecksMutableTreeStateAfterMaterialsMatch(string change)
    {
        using var f = new Fixture(harvested: true);
        var (_, inventory) = f.AttachStack();
        var harvested = f.CaptureHarvestCheck(inventory);
        Assert.True(harvested());
        switch (change)
        {
            case "life": NativePartialYieldFixture.Set(f.Life, "<IsDead>k__BackingField", false); break;
            case "cut": f.Cuttable.GetType().GetMethod("BlockLeftoverModel")!.Invoke(f.Cuttable, null); break;
            case "decorator": f.CuttableSpec.GetType().GetProperty("Yielder")!.SetValue(f.CuttableSpec, null); break;
            case "owner": f.GiveForeignOwner(f.Tree); break;
        }
        Assert.False(harvested());
        // The independent native read establishes removal. Death is a separate condition.
        Assert.Equal(f.ObserveHarvest() && f.IsDead, harvested());
    }

    [Fact]
    public void DeathRemoverPreventsReusingTheRemovedWoodAsAHarvest()
    {
        using var f = new Fixture(harvested: true);
        var (_, inventory) = f.AttachStack();
        f.Components.Add(Activator.CreateInstance(f.Native.Type("Timberborn.Cutting",
            "Timberborn.Cutting.DeadCuttableYieldRemoverSpec"))!);
        Assert.False(f.CaptureHarvestCheck(inventory)());
        Assert.False(f.ObserveHarvest());
    }

    [Fact]
    public void MatchingTheYieldDoesNotAuthorizeAChangedDecoratorBinding()
    {
        using var f = new Fixture();
        Assert.True(f.ObserveMatched());
        var spec = f.CuttableSpec.GetType().GetProperty("Yielder")!;
        var prior = spec.GetValue(f.CuttableSpec)!;
        // Keep the entity list, yielder and quantity unchanged. Only the
        // decorator's link to that same declaration has been lost.
        spec.SetValue(f.CuttableSpec, null);
        Assert.False(f.ObserveMatched());
        spec.SetValue(f.CuttableSpec, prior);
        Assert.True(f.ObserveMatched());
        var role = f.CuttableSpec.GetType().GetProperty("RemoveOnCut")!;
        var original = (bool)role.GetValue(f.CuttableSpec)!;
        role.SetValue(f.CuttableSpec, !original);
        Assert.False(f.ObserveMatched());
        role.SetValue(f.CuttableSpec, original);
        Assert.True(f.ObserveMatched());
    }

    [Theory]
    [InlineData("spec-only")]
    [InlineData("component-only")]
    [InlineData("remove-on-cut")]
    [InlineData("missing-tree")]
    [InlineData("duplicate-name")]
    [InlineData("foreign-yielder")]
    [InlineData("changed-declared-yield")]
    public void ExactNativeCompositionRefusesUnprovedWoodRetention(string change)
    {
        using var f = new Fixture();
        Assert.True(f.Observe()); // Prime policy reuse before changing native facts.
        switch (change)
        {
            case "spec-only": f.Components.Add(Activator.CreateInstance(f.Native.Type("Timberborn.Cutting", "Timberborn.Cutting.DeadCuttableYieldRemoverSpec"))!); break;
            case "component-only": f.Components.Add(RuntimeHelpers.GetUninitializedObject(f.Native.Type("Timberborn.Cutting", "Timberborn.Cutting.DeadCuttableYieldRemover"))); break;
            case "remove-on-cut": f.CuttableSpec.GetType().GetProperty("RemoveOnCut")!.SetValue(f.CuttableSpec, true); break;
            case "missing-tree": f.Indices[f.Tree.GetType()] = null; break;
            case "duplicate-name":
                f.Indices[f.Native.YielderType] = new List<int> { (int)f.Indices[f.Native.YielderType]!, f.Components.Count };
                f.Components.Add(f.Native.NewYielder("Cuttable", "Log"));
                break;
            case "foreign-yielder": NativePartialYieldFixture.Set(f.Cuttable, "<Yielder>k__BackingField", f.Native.NewYielder("Cuttable", "Log")); break;
            case "changed-declared-yield":
                var spec = f.Native.YielderType.GetProperty("YielderSpec")!.GetValue(f.Yielder)!;
                var yield = spec.GetType().GetProperty("Yield")!.GetValue(spec)!;
                yield.GetType().GetProperty("Amount")!.SetValue(yield, 3);
                break;
        }
        Assert.False(f.Observe());
        Assert.Equal(2, f.Native.RawQuantity(f.Yielder));
    }

    [Fact]
    public void PolicyReuseDetectsSameLengthReplacementAndRemoval()
    {
        using var f = new Fixture();
        var harmless = new object();
        f.Components.Add(harmless);
        Assert.True(f.Observe());
        var spec = Activator.CreateInstance(f.Native.Type("Timberborn.Cutting", "Timberborn.Cutting.DeadCuttableYieldRemoverSpec"))!;
        f.Components[^1] = spec;
        Assert.False(f.Observe());
        Assert.False(f.Observe());
        f.Components[^1] = harmless;
        Assert.True(f.Observe());
        f.Components.Add(spec);
        Assert.False(f.Observe());
        f.Components.RemoveAt(f.Components.Count - 1);
        Assert.True(f.Observe());
    }

    private sealed class Fixture : IDisposable
    {
        internal readonly NativePartialYieldFixture Native = new();
        internal readonly object Entity, Tree, Cuttable, CuttableSpec, Yielder, Life;
        internal readonly List<object> Components;
        internal readonly IDictionary Indices;
        private readonly object _body;
        private readonly object _evidence;
        private readonly object _declarations, _stackDeclaration;

        internal Fixture(bool capturedStock = false, bool harvested = false)
        {
            using var archive = ZipFile.OpenRead(Path.Combine(Path.GetDirectoryName(Native.Type("Timberborn.Cutting", "Timberborn.Cutting.Cuttable").Assembly.Location)!,
                "../StreamingAssets/Modding/Blueprints.zip"));
            using var stream = archive.GetEntry("NaturalResources/Trees/Pine/Pine.blueprint.json")!.Open();
            using var blueprint = JsonDocument.Parse(stream);
            Assert.True(blueprint.RootElement.TryGetProperty("TreeComponentSpec", out _));
            Assert.False(blueprint.RootElement.TryGetProperty("DeadCuttableYieldRemoverSpec", out _));
            var cuttableDefinition = blueprint.RootElement.GetProperty("CuttableSpec");
            var named = cuttableDefinition.GetProperty("Yielder");
            string name = named.GetProperty("YielderComponentName").GetString()!;
            string good = named.GetProperty("Yield").GetProperty("Id").GetString()!;
            int amount = named.GetProperty("Yield").GetProperty("Amount").GetInt32();
            Yielder = Native.NewYielder(name, good);
            var spec = Native.YielderType.GetProperty("YielderSpec")!.GetValue(Yielder)!;
            var yield = spec.GetType().GetProperty("Yield")!.GetValue(spec)!;
            yield.GetType().GetProperty("Amount")!.SetValue(yield, amount);
            Native.InitializePlantYield(Yielder, spec, good, amount);
            Entity = RuntimeHelpers.GetUninitializedObject(Native.Type("Timberborn.EntitySystem", "Timberborn.EntitySystem.EntityComponent"));
            Tree = RuntimeHelpers.GetUninitializedObject(Native.Type("Timberborn.Forestry", "Timberborn.Forestry.TreeComponent"));
            Cuttable = RuntimeHelpers.GetUninitializedObject(Native.Type("Timberborn.Cutting", "Timberborn.Cutting.Cuttable"));
            CuttableSpec = Activator.CreateInstance(Native.Type("Timberborn.Cutting", "Timberborn.Cutting.CuttableSpec"))!;
            CuttableSpec.GetType().GetProperty("RemoveOnCut")!.SetValue(CuttableSpec, cuttableDefinition.GetProperty("RemoveOnCut").GetBoolean());
            CuttableSpec.GetType().GetProperty("Yielder")!.SetValue(CuttableSpec, spec);
            NativePartialYieldFixture.Set(Cuttable, "_cuttableSpec", CuttableSpec);
            NativePartialYieldFixture.Set(Cuttable, "<Yielder>k__BackingField", Yielder);
            Life = RuntimeHelpers.GetUninitializedObject(Native.Type("Timberborn.NaturalResourcesLifecycle",
                "Timberborn.NaturalResourcesLifecycle.LivingNaturalResource"));
            NativePartialYieldFixture.Set(Life, "<IsDead>k__BackingField", true);
            Components = [Entity, Tree, Cuttable, Yielder, CuttableSpec, Life];
            var cache = RuntimeHelpers.GetUninitializedObject(Native.Type("Timberborn.BaseComponentSystem", "Timberborn.BaseComponentSystem.ComponentCache"));
            var map = Activator.CreateInstance(Native.Type("Timberborn.BaseComponentSystem", "Timberborn.BaseComponentSystem.TypeIndexMap"))!;
            Indices = (IDictionary)NativePartialYieldFixture.Get(map, "_typeIndex");
            Indices.Add(Native.Type("Timberborn.Growing", "Timberborn.Growing.Growable"), null);
            for (int index = 0; index < Components.Count; index++) Indices.Add(Components[index].GetType(), index);
            NativePartialYieldFixture.Set(cache, "_components", Components);
            NativePartialYieldFixture.Set(cache, "_typeIndexMap", map);
            var field = CacheField;
            foreach (var component in Components.Where(field.DeclaringType!.IsInstanceOfType))
                field.SetValue(component, cache);

            var provider = Native.ModType("Wildfire.Timberborn.Runtime.TimberbornInitialWorldProjectionProvider");
            var role = Enum.Parse(Native.ModType("Wildfire.Timberborn.Mapping.TimberbornCapturedYieldRole"), "Cuttable");
            if (harvested) Native.YielderType.GetMethod("RemoveRemainingYield")!.Invoke(Yielder, null);
            var captured = provider.GetMethod("CaptureNamedYield", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [Yielder, role, false])!;
            var coordinate = Activator.CreateInstance(Native.ModType("Wildfire.Timberborn.Mapping.TimberbornCellCoordinates"), 0, 0, 0)!;
            var footprint = Activator.CreateInstance(Native.ModType("Wildfire.Timberborn.Mapping.TimberbornMaterialFootprintSlot"), coordinate, 0)!;
            var shape = Enum.Parse(Native.ModType("Wildfire.Timberborn.Mapping.TimberbornInitialBodyShape"), "Tree");
            var id = Guid.NewGuid();
            var stackRole = Enum.Parse(Native.ModType("Wildfire.Timberborn.Mapping.TimberbornNativeInventoryRole"), "GoodStack");
            _stackDeclaration = Activator.CreateInstance(Native.ModType("Wildfire.Timberborn.Mapping.TimberbornInventoryDeclaration"),
                stackRole, "GoodStack")!;
            _declarations = Activator.CreateInstance(Native.ModType("Wildfire.Timberborn.Mapping.TimberbornBodyInventoryDeclarations"),
                id, ArrayOf(_stackDeclaration))!;
            var goods = Native.ModType("Wildfire.Timberborn.Consequences.TimberbornStoredGoodStack");
            var stock = capturedStock ? ArrayOf(Activator.CreateInstance(goods, "Log", 1)!) : Array.CreateInstance(goods, 0);
            var inventory = Activator.CreateInstance(Native.ModType("Wildfire.Timberborn.Mapping.TimberbornInventoryMaterial"),
                _stackDeclaration, true, stock)!;
            _body = Activator.CreateInstance(Native.ModType("Wildfire.Timberborn.Mapping.TimberbornInitialMaterialBody"), id, "Pine", shape,
                ArrayOf(footprint), ArrayOf(captured), ArrayOf(inventory), null, harvested)!;
            _evidence = Activator.CreateInstance(Native.ModType("Wildfire.Timberborn.Runtime.TimberbornPlantEvidence"))!;
        }

        internal (bool Supported, bool Harvested, bool Empty) Lifecycle()
        {
            var provider = Native.ModType("Wildfire.Timberborn.Runtime.TimberbornInitialWorldProjectionProvider");
            var reader = RuntimeHelpers.GetUninitializedObject(provider);
            NativePartialYieldFixture.Set(reader, "_plants", _evidence);
            var state = provider.GetMethod("ReadState", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(reader, [Entity, _body, _declarations, null])!;
            bool ReadFlag(string name) => (bool)state.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.NonPublic)!
                .GetValue(state)!;
            return (ReadFlag("SupportsRetainedTreeMaterial"), ReadFlag("SupportsHarvestedTreeStock"), ReadFlag("SupportsEmptyTreeRemnant"));
        }

        private object? _links;
        internal bool ObserveMatched()
        {
            _links ??= _evidence.GetType().GetMethod("BindYield",
                BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [Entity, _body])!;
            return (bool)_links.GetType().GetMethod("Supports",
                BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(_links, [Native.GroupOwner(Entity)])!;
        }
        internal void AddLog(object inventory)
        {
            var storage = NativePartialYieldFixture.Get(inventory, "_storage");
            storage.GetType().GetMethod("Add", [Native.AmountType])!.Invoke(storage, [Activator.CreateInstance(Native.AmountType, "Log", 1)]);
        }

        internal bool MatchedEmpty() => (bool)_evidence.GetType().GetMethod("HasEmptyHarvestStack",
            BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [Entity, _body])!;

        internal bool IsDead => (bool)Life.GetType().GetProperty("IsDead")!.GetValue(Life)!;
        internal bool Observe() => Lifecycle().Supported;
        internal bool ObserveHarvest() => (bool)_evidence.GetType().GetMethod("ObserveHarvest",
            BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(_evidence, [Entity, _body])!;

        internal (object Stack, object Inventory) AttachStack()
        {
            var stack = RuntimeHelpers.GetUninitializedObject(Native.Type("Timberborn.GoodStackSystem", "Timberborn.GoodStackSystem.GoodStack"));
            var inventory = RuntimeHelpers.GetUninitializedObject(Native.Type("Timberborn.InventorySystem", "Timberborn.InventorySystem.Inventory"));
            NativePartialYieldFixture.Set(inventory, "_storage", Activator.CreateInstance(Native.Type("Timberborn.Goods", "Timberborn.Goods.GoodRegistry"))!);
            NativePartialYieldFixture.Set(stack, "<Inventory>k__BackingField", inventory);
            foreach (var component in new[] { stack, inventory })
            {
                Indices.Add(component.GetType(), Components.Count); Components.Add(component);
                ShareOwner(component);
            }
            return (stack, inventory);
        }
        private (object Bindings, object Facts) CapturePlant(object inventory)
        {
            Indices.Add(Native.Type("Timberborn.Gathering", "Timberborn.Gathering.Gatherable"), null);
            Indices.Add(Native.Type("Timberborn.TemplateSystem", "Timberborn.TemplateSystem.TemplateSpec"), null);
            var provider = Native.ModType("Wildfire.Timberborn.Runtime.TimberbornInitialWorldProjectionProvider");
            var plant = provider.GetNestedType("PlantBindings", BindingFlags.NonPublic)!;
            var declared = Native.ModType("Wildfire.Timberborn.Runtime.TimberbornDeclaredInventory");
            var inventories = ArrayOf(Activator.CreateInstance(declared, _stackDeclaration, inventory)!);
            var bindings = plant.GetMethod("Observe", BindingFlags.Static | BindingFlags.NonPublic)!
                .Invoke(null, [Entity, _body, inventories])!;
            var capture = provider.GetNestedType("CapturedNativeBody", BindingFlags.NonPublic)!;
            var facts = Activator.CreateInstance(capture, null, _body, null, inventories, _declarations, bindings, null)!;
            return (bindings, facts);
        }

        internal Func<bool> CaptureHarvestCheck(object inventory)
        {
            var (bindings, _) = CapturePlant(inventory);
            var compare = bindings.GetType().GetMethod("IsHarvestedTree", BindingFlags.Instance | BindingFlags.NonPublic)!;
            return () => (bool)compare.Invoke(bindings, [Native.GroupOwner(Entity), _body])!;
        }

        internal Func<object, bool> CaptureStackCheck(object inventory)
        {
            var (bindings, facts) = CapturePlant(inventory);
            var compare = bindings.GetType().GetMethod("MatchesStackOwner", BindingFlags.Instance | BindingFlags.NonPublic)!;
            return owner => (bool)compare.Invoke(bindings, [owner, facts])!;
        }

        private FieldInfo CacheField => Native.Type("Timberborn.BaseComponentSystem", "Timberborn.BaseComponentSystem.BaseComponent")
            .GetField("_componentCache", BindingFlags.Instance | BindingFlags.NonPublic)!;

        internal void ShareOwner(object component) => CacheField.SetValue(component, CacheField.GetValue(Cuttable));

        internal void GiveForeignOwner(object component) =>
            SplitCache(component, RuntimeHelpers.GetUninitializedObject(Entity.GetType()));

        internal void SplitCache(object component, object owner)
        {
            var original = CacheField.GetValue(component)!;
            var foreign = RuntimeHelpers.GetUninitializedObject(original.GetType());
            var components = new List<object>(Components) { [0] = owner };
            NativePartialYieldFixture.Set(foreign, "_components", components);
            NativePartialYieldFixture.Set(foreign, "_typeIndexMap", NativePartialYieldFixture.Get(original, "_typeIndexMap"));
            CacheField.SetValue(component, foreign);
        }
        private static Array ArrayOf(object value) { var array = Array.CreateInstance(value.GetType(), 1); array.SetValue(value, 0); return array; }
        public void Dispose() => Native.Dispose();
    }
}
