using System.Collections;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;

namespace Wildfire.Timberborn.Tests;

public sealed class NativeRetainedCropMaterialEvidenceTests
{
    [Fact]
    public void SameComponentsCannotHideACropPointingAtAnotherYield()
    {
        using var f = new Fixture();
        Assert.True(f.ObserveMatched());
        var other = RuntimeHelpers.GetUninitializedObject(f.Cuttable.GetType());
        NativePartialYieldFixture.Set(other, "<Yielder>k__BackingField", f.Native.NewYielder("Cuttable", "CanolaSeeds"));
        NativePartialYieldFixture.Set(f.Crop, "_cuttable", other);
        Assert.False(f.ObserveMatched());
        Assert.False(f.Observe());
        NativePartialYieldFixture.Set(f.Crop, "_cuttable", f.Cuttable);
        Assert.True(f.ObserveMatched());
    }

    [Fact]
    public void ActualCanolaHarvestDisableRetainsExactPhysicalBodyEvidence()
    {
        using var f = new Fixture();
        Assert.True(f.Observe());
        int events = 0;
        f.Native.YielderType.GetEvent("YieldAdded")!.AddEventHandler(f.Yielder, (EventHandler)((_, _) => events++));
        f.Native.YielderType.GetEvent("YieldDecreased")!.AddEventHandler(f.Yielder, (EventHandler)((_, _) => events++));
        f.Crop.GetType().GetMethod("Disable", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(f.Crop, null);
        Assert.Equal(0, f.Native.Quantity(f.Yielder));
        Assert.True(f.Observe());
        Assert.Equal(3, f.Native.RawQuantity(f.Yielder));
        Assert.Equal(0, events);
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
    [InlineData("retains-on-cut")]
    [InlineData("missing-crop")]
    [InlineData("duplicate-name")]
    [InlineData("foreign-yielder")]
    [InlineData("changed-declared-yield")]
    public void ExactNativeCompositionRefusesUnprovedDeadCropRetention(string change)
    {
        using var f = new Fixture();
        Assert.True(f.Observe()); // Prime policy reuse before changing native facts.
        switch (change)
        {
            case "spec-only": f.Components.Add(Activator.CreateInstance(f.Native.Type("Timberborn.Cutting", "Timberborn.Cutting.DeadCuttableYieldRemoverSpec"))!); break;
            case "component-only": f.Components.Add(RuntimeHelpers.GetUninitializedObject(f.Native.Type("Timberborn.Cutting", "Timberborn.Cutting.DeadCuttableYieldRemover"))); break;
            case "retains-on-cut": f.CuttableSpec.GetType().GetProperty("RemoveOnCut")!.SetValue(f.CuttableSpec, false); break;
            case "missing-crop": f.Indices[f.Crop.GetType()] = null; break;
            case "duplicate-name":
                f.Indices[f.Native.YielderType] = new List<int> { (int)f.Indices[f.Native.YielderType]!, f.Components.Count };
                f.Components.Add(f.Native.NewYielder("Cuttable", "CanolaSeeds"));
                break;
            case "foreign-yielder": NativePartialYieldFixture.Set(f.Cuttable, "<Yielder>k__BackingField", f.Native.NewYielder("Cuttable", "CanolaSeeds")); break;
            case "changed-declared-yield":
                var spec = f.Native.YielderType.GetProperty("YielderSpec")!.GetValue(f.Yielder)!;
                var yield = spec.GetType().GetProperty("Yield")!.GetValue(spec)!;
                yield.GetType().GetProperty("Amount")!.SetValue(yield, 4);
                break;
        }
        Assert.False(f.Observe());
        Assert.Equal(3, f.Native.RawQuantity(f.Yielder));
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

    [Fact]
    public void FreshCropFactsChooseTheChecksButDoNotApproveTheLiveYield()
    {
        using var f = new Fixture();
        Assert.Equal("None", f.CaptureCandidate());
        f.AddTemplate();
        Assert.Equal("Plant", f.CaptureCandidate());

        var life = f.Native.Type("Timberborn.NaturalResourcesLifecycle", "Timberborn.NaturalResourcesLifecycle.LivingNaturalResource");
        f.Indices[life] = f.Components.Count;
        f.Components.Add(RuntimeHelpers.GetUninitializedObject(life));
        Assert.Equal("StandingCrop", f.CaptureCandidate());
        Assert.True(f.ObserveMatched());
        f.CuttableSpec.GetType().GetProperty("RemoveOnCut")!.SetValue(f.CuttableSpec, false);
        Assert.False(f.ObserveMatched());
        Assert.Equal("StandingCrop", f.CaptureCandidate());
        f.Components.Add(Activator.CreateInstance(f.Native.Type("Timberborn.Cutting", "Timberborn.Cutting.DeadCuttableYieldRemoverSpec"))!);
        Assert.Equal("Plant", f.CaptureCandidate());
    }

    [Fact]
    public void RefreshedCropUsesTheCacheThatPassedItsOwnAdmission()
    {
        using var f = new Fixture();
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var provider = f.Native.ModType("Wildfire.Timberborn.Runtime.TimberbornInitialWorldProjectionProvider");
        var block = RuntimeHelpers.GetUninitializedObject(f.Native.Type("Timberborn.BlockSystem", "Timberborn.BlockSystem.BlockObject"));
        f.Indices[block.GetType()] = f.Components.Count;
        f.Components.Add(block);
        var original = f.BindComponents();
        var identity = Activator.CreateInstance(provider.GetNestedType("BlockIdentity", BindingFlags.NonPublic)!,
            f.Entity, block, f.Id, null, null)!;
        var type = provider.GetNestedType("BodyCheck", BindingFlags.NonPublic)!;
        var unclassified = Activator.CreateInstance(type, identity, f.CaptureFacts(), false, true)!;
        object Refresh(object check) => type.GetMethod("WithVerifiedFacts", flags)!.Invoke(check, [f.CaptureFacts()])!;
        var owner = type.GetProperty("OwnerCache", flags)!;
        var owns = owner.PropertyType.GetMethod("Owns", flags)!;
        bool Bound(object check) => (bool)owns.Invoke(owner.GetValue(check), [block])!;
        bool supported = owner.PropertyType.GetField("Cache", flags | BindingFlags.Static)!.GetValue(null) is not null;
        Assert.False(Bound(unclassified));
        f.AddTemplate();
        var first = Refresh(unclassified);
        Assert.Equal(supported, Bound(first));

        // The same entity and block cannot authorize another material owner's facts.
        var candidate = type.GetProperty("Candidate", flags)!;
        Assert.Equal("Plant", candidate.GetValue(first)!.ToString());
        var other = Activator.CreateInstance(provider.GetNestedType("BlockIdentity", BindingFlags.NonPublic)!,
            f.Entity, block, Guid.NewGuid(), null, null)!;
        var mismatched = Activator.CreateInstance(type, other, f.CaptureFacts(), false, true)!;
        Assert.Equal("None", candidate.GetValue(mismatched)!.ToString());

        // Same entities and component order, but a new shared cache. Both
        // native lookups must resolve again before replacing the proof.
        f.BindComponents();
        Assert.False(Bound(first));
        Assert.Equal(true, identity.GetType().GetMethod("SameOwner", flags)!.Invoke(identity, null));
        var refreshed = Refresh(first);
        Assert.Equal(supported, Bound(refreshed));
        Assert.False(Bound(first));
        f.CacheField.SetValue(block, original);
        Assert.False(Bound(refreshed));
    }

    private sealed class Fixture : IDisposable
    {
        internal readonly NativePartialYieldFixture Native = new();
        internal readonly object Entity, Crop, Cuttable, CuttableSpec, Yielder;
        internal readonly List<object> Components;
        internal readonly IDictionary Indices;
        internal readonly Guid Id = Guid.NewGuid();
        internal readonly FieldInfo CacheField;
        private readonly object _map;
        private readonly object _body;
        private readonly object _evidence;

        internal Fixture()
        {
            using var archive = ZipFile.OpenRead(Path.Combine(Path.GetDirectoryName(Native.Type("Timberborn.Cutting", "Timberborn.Cutting.Cuttable").Assembly.Location)!,
                "../StreamingAssets/Modding/Blueprints.zip"));
            using var stream = archive.GetEntry("NaturalResources/Crops/Canola/Canola.blueprint.json")!.Open();
            using var blueprint = JsonDocument.Parse(stream);
            Assert.True(blueprint.RootElement.TryGetProperty("CropSpec", out _));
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
            Crop = RuntimeHelpers.GetUninitializedObject(Native.Type("Timberborn.Fields", "Timberborn.Fields.Crop"));
            Cuttable = RuntimeHelpers.GetUninitializedObject(Native.Type("Timberborn.Cutting", "Timberborn.Cutting.Cuttable"));
            CuttableSpec = Activator.CreateInstance(Native.Type("Timberborn.Cutting", "Timberborn.Cutting.CuttableSpec"))!;
            CuttableSpec.GetType().GetProperty("RemoveOnCut")!.SetValue(CuttableSpec, cuttableDefinition.GetProperty("RemoveOnCut").GetBoolean());
            CuttableSpec.GetType().GetProperty("Yielder")!.SetValue(CuttableSpec, spec);
            NativePartialYieldFixture.Set(Cuttable, "_cuttableSpec", CuttableSpec);
            NativePartialYieldFixture.Set(Cuttable, "<Yielder>k__BackingField", Yielder);
            NativePartialYieldFixture.Set(Crop, "_cuttable", Cuttable);
            NativePartialYieldFixture.Set(Entity, "<EntityId>k__BackingField", Id);
            Components = [Entity, Crop, Cuttable, Yielder, CuttableSpec];
            _map = Activator.CreateInstance(Native.Type("Timberborn.BaseComponentSystem", "Timberborn.BaseComponentSystem.TypeIndexMap"))!;
            Indices = (IDictionary)NativePartialYieldFixture.Get(_map, "_typeIndex");
            // Model the empty native lookup slots as well as the attached components.
            foreach (var (assembly, componentName) in new[] { ("GoodStackSystem", "GoodStack"), ("Gathering", "Gatherable"),
                ("Growing", "Growable"), ("NaturalResourcesLifecycle", "LivingNaturalResource"), ("TemplateSystem", "TemplateSpec") })
            {
                var type = Native.Type($"Timberborn.{assembly}", $"Timberborn.{assembly}.{componentName}");
                Indices.Add(type, null);
            }
            Indices[Native.ModType("Wildfire.Timberborn.FireBell.NaturalWaterIntakeSpec")] = null;
            for (int index = 0; index < Components.Count; index++) Indices.Add(Components[index].GetType(), index);
            var baseType = Native.Type("Timberborn.BaseComponentSystem", "Timberborn.BaseComponentSystem.BaseComponent");
            CacheField = baseType.GetField("_componentCache", BindingFlags.Instance | BindingFlags.NonPublic)!;
            BindComponents();

            var provider = Native.ModType("Wildfire.Timberborn.Runtime.TimberbornInitialWorldProjectionProvider");
            var role = Enum.Parse(Native.ModType("Wildfire.Timberborn.Mapping.TimberbornCapturedYieldRole"), "Cuttable");
            var captured = provider.GetMethod("CaptureNamedYield", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [Yielder, role, true])!;
            var coordinate = Activator.CreateInstance(Native.ModType("Wildfire.Timberborn.Mapping.TimberbornCellCoordinates"), 0, 0, 0)!;
            var footprint = Activator.CreateInstance(Native.ModType("Wildfire.Timberborn.Mapping.TimberbornMaterialFootprintSlot"), coordinate, 0)!;
            var shape = Enum.Parse(Native.ModType("Wildfire.Timberborn.Mapping.TimberbornInitialBodyShape"), "Crop");
            _body = Activator.CreateInstance(Native.ModType("Wildfire.Timberborn.Mapping.TimberbornInitialMaterialBody"), Id, "Canola", shape,
                ArrayOf(footprint), ArrayOf(captured), Array.CreateInstance(Native.ModType("Wildfire.Timberborn.Mapping.TimberbornInventoryMaterial"), 0), null)!;
            _evidence = Activator.CreateInstance(Native.ModType("Wildfire.Timberborn.Runtime.TimberbornPlantEvidence"))!;
        }

        internal object BindComponents()
        {
            var cache = RuntimeHelpers.GetUninitializedObject(CacheField.FieldType);
            NativePartialYieldFixture.Set(cache, "_components", Components);
            NativePartialYieldFixture.Set(cache, "_typeIndexMap", _map);
            foreach (var component in Components.Where(CacheField.DeclaringType!.IsInstanceOfType))
                CacheField.SetValue(component, cache);
            return cache;
        }

        internal void AddTemplate()
        {
            var template = Activator.CreateInstance(Native.Type("Timberborn.TemplateSystem", "Timberborn.TemplateSystem.TemplateSpec"))!;
            template.GetType().GetProperty("TemplateName")!.SetValue(template, "Canola");
            Indices[template.GetType()] = Components.Count;
            Components.Add(template);
        }

        internal string CaptureCandidate()
        {
            var facts = CaptureFacts();
            return facts.GetType().GetProperty("Candidate", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(facts)!.ToString()!;
        }

        internal object CaptureFacts()
        {
            var provider = Native.ModType("Wildfire.Timberborn.Runtime.TimberbornInitialWorldProjectionProvider");
            var plant = provider.GetNestedType("PlantBindings", BindingFlags.NonPublic)!;
            var empty = Array.CreateInstance(Native.ModType("Wildfire.Timberborn.Runtime.TimberbornDeclaredInventory"), 0);
            var bindings = plant.GetMethod("Observe", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [Entity, _body, empty]);
            var capture = provider.GetNestedType("CapturedNativeBody", BindingFlags.NonPublic)!;
            return Activator.CreateInstance(capture, null, _body, null, empty, null, bindings, null)!;
        }

        private object? _links;
        internal bool ObserveMatched()
        {
            _links ??= _evidence.GetType().GetMethod("BindYield",
                BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [Entity, _body])!;
            return (bool)_links.GetType().GetMethod("Supports",
                BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(_links, [Native.GroupOwner(Entity)])!;
        }
        internal bool Observe() => Read("SupportsCrop");
        private bool Read(string name) => (bool)_evidence.GetType().GetMethod(name,
            BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(_evidence, [Entity, _body])!;
        private static Array ArrayOf(object value) { var array = Array.CreateInstance(value.GetType(), 1); array.SetValue(value, 0); return array; }
        public void Dispose() => Native.Dispose();
    }
}
